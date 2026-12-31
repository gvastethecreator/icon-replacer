using System.Diagnostics;
using System.Runtime.InteropServices;
using IconReplacer.AppModel;
using IconReplacer.App.Views;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace IconReplacer.App;

public enum WindowShape
{
    /// <summary>Beside the folder. Leaves when it loses focus, like the menu it replaces.</summary>
    Panel,

    /// <summary>Only the undo bar. Leaves by itself.</summary>
    Bar,

    /// <summary>A normal window with the whole library.</summary>
    Library
}

public sealed partial class IconWindow : Window
{
    private static readonly TimeSpan BarTime = TimeSpan.FromSeconds(8);

    private readonly IconPage _page = new();
    private readonly DispatcherQueueTimer _barTimer;
    private readonly nint _handle;
    private readonly (double Width, double Height) _libraryFrame;
    private PointInt32 _anchor;
    private nint _returnTo;
    private Action? _stopResize;

    public IconWindow()
    {
        Title = "Icon Replacer";
        Content = _page;
        _handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(_page.DragArea);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        SetFrame();

        // Measure the extended title bar before switching to the floating presenter.
        var scale = GetDpiForWindow(_handle) / 96.0;
        _libraryFrame = ((AppWindow.Size.Width - AppWindow.ClientSize.Width) / scale,
            (AppWindow.Size.Height - AppWindow.ClientSize.Height) / scale);

        _barTimer = DispatcherQueue.CreateTimer();
        _barTimer.Interval = BarTime;
        _barTimer.IsRepeating = false;
        _barTimer.Tick += (_, _) =>
        {
            if (_page.PointerIsOver || _page.HoldOpen)
            {
                _barTimer.Start();
            }
            else
            {
                Dismiss();
            }
        };

        AppWindow.Closing += (_, closing) =>
        {
            closing.Cancel = true;
            Dismiss();
        };
        Activated += (_, change) =>
        {
            if (change.WindowActivationState != WindowActivationState.Deactivated)
            {
                _page.WindowActivated();
            }
            else if (Shape == WindowShape.Panel && !_page.HoldOpen)
            {
                Dismiss();
            }
        };
        _page.CloseRequested += Dismiss;
        _page.EnlargeRequested += Enlarge;
        _page.ShrinkRequested += Shrink;
        _page.ChangeFinished += ShowBar;
        _page.ActualThemeChanged += (_, _) => PaintCaption();
        _page.Loaded += (_, _) =>
        {
            if (IsShown && Shape != WindowShape.Bar)
            {
                _page.FocusSearch();
            }
        };
        PaintCaption();
    }

    public event Action? Hidden;

    public WindowShape Shape { get; private set; }

    public bool IsShown { get; private set; }

    public bool CanReuse => !_page.HoldOpen;

    private OverlappedPresenter Presenter => (OverlappedPresenter)AppWindow.Presenter;

    public void ShowLibrary()
    {
        if (!IsShown)
        {
            _page.Start(new ChangeIconRequest([], [], null, null), WindowShape.Library);
            Shape = WindowShape.Library;
            UseLibraryFrame();
            AppWindow.MoveAndResize(LibraryBounds(DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary)));
        }

        if (Presenter.State == OverlappedPresenterState.Minimized)
        {
            Presenter.Restore();
        }

        Reveal();
    }

    public void ShowPanel(ChangeIconRequest request)
    {
        var front = GetForegroundWindow();
        if (front != _handle)
        {
            _returnTo = front;
        }

        var reopening = IsShown && Shape == WindowShape.Bar;
        _barTimer.Stop();
        _stopResize?.Invoke();
        if (request is { PointerX: { } x, PointerY: { } y })
        {
            _anchor = new PointInt32(x, y);
        }
        else if (GetCursorPos(out var pointer))
        {
            _anchor = pointer;
        }

        Shape = WindowShape.Panel;
        UseFloatingFrame();
        _page.Start(request, WindowShape.Panel);
        var bounds = Beside(_anchor, 376, 520);
        if (reopening)
        {
            // Present the panel before exposing pixels beyond the old bar.
            Resize(bounds);
        }
        else
        {
            AppWindow.MoveAndResize(bounds);
        }
        Reveal();
    }

    private void Reveal()
    {
        IsShown = true;
        AppWindow.Show(true);
        Activate();
        SetForegroundWindow(_handle);
        if (_page.IsLoaded)
        {
            _page.FocusSearch();
        }
    }

    private void ShowBar()
    {
        if (!IsShown || Shape == WindowShape.Library)
        {
            return;
        }

        Shape = WindowShape.Bar;
        _barTimer.Stop();
        var size = _page.ShowBar();
        Resize(Beside(_anchor, size.Width, size.Height));
        if (!_page.HasProblem)
        {
            _barTimer.Start();
        }
    }

    private void Shrink()
    {
        Shape = WindowShape.Panel;
        UseFloatingFrame();
        Resize(Beside(_anchor, 376, 520), WindowShape.Panel);
    }

    private void Enlarge()
    {
        Shape = WindowShape.Library;
        Resize(LibraryBounds(DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest)), WindowShape.Library);
    }

    private void Dismiss()
    {
        if (!IsShown)
        {
            return;
        }

        IsShown = false;
        _barTimer.Stop();
        _stopResize?.Invoke();
        var hadFocus = GetForegroundWindow() == _handle;
        AppWindow.Hide();
        if (hadFocus && Shape != WindowShape.Library && _returnTo != 0)
        {
            SetForegroundWindow(_returnTo);
        }

        Hidden?.Invoke();
    }

    private void UseFloatingFrame()
    {
        if (Presenter.State != OverlappedPresenterState.Restored)
        {
            Presenter.Restore();
        }

        Presenter.PreferredMinimumWidth = null;
        Presenter.PreferredMinimumHeight = null;
        Presenter.IsResizable = false;
        Presenter.IsAlwaysOnTop = true;
        Presenter.SetBorderAndTitleBar(true, false);
        SetTaskbarVisibility(false);
        SetFrame();
    }

    private void UseLibraryFrame()
    {
        Presenter.SetBorderAndTitleBar(true, true);
        Presenter.IsAlwaysOnTop = false;
        Presenter.IsResizable = true;
        SetTaskbarVisibility(true);
        SetFrame();
        var scale = GetDpiForWindow(_handle) / 96.0;
        Presenter.PreferredMinimumWidth = (int)(440 * scale);
        Presenter.PreferredMinimumHeight = (int)(360 * scale);
    }

    private void SetTaskbarVisibility(bool show)
    {
        // AppWindow.IsShownInSwitchers requires a shell on the current desktop.
        // An unowned tool window stays out of both the taskbar and Alt+Tab.
        const int extendedStyle = -20;
        const int toolWindow = 0x00000080;
        const int appWindow = 0x00040000;
        var style = GetWindowLongW(_handle, extendedStyle);
        var updated = show ? (style & ~toolWindow) | appWindow : (style & ~appWindow) | toolWindow;
        if (style != updated)
        {
            SetWindowLongW(_handle, extendedStyle, updated);
        }
    }

    /// <summary>Asks Windows for round corners and no outline.</summary>
    private void SetFrame()
    {
        const int cornerPreference = 33;
        const int borderColor = 34;
        var round = 2;
        var none = unchecked((int)0xFFFFFFFE);
        _ = DwmSetWindowAttribute(_handle, cornerPreference, round, sizeof(int));
        _ = DwmSetWindowAttribute(_handle, borderColor, none, sizeof(int));
    }

    private void PaintCaption()
    {
        var ink = _page.ActualTheme == ElementTheme.Light ? Colors.Black : Colors.White;
        var bar = AppWindow.TitleBar;
        bar.ButtonForegroundColor = ink;
        bar.ButtonHoverForegroundColor = ink;
        bar.ButtonPressedForegroundColor = ink;
        bar.ButtonInactiveForegroundColor = Colors.Gray;
        bar.ButtonHoverBackgroundColor = ColorHelper.FromArgb(40, ink.R, ink.G, ink.B);
        bar.ButtonPressedBackgroundColor = ColorHelper.FromArgb(70, ink.R, ink.G, ink.B);
    }

    private RectInt32 Beside(PointInt32 anchor, double width, double height)
    {
        var area = DisplayArea.GetFromPoint(anchor, DisplayAreaFallback.Nearest);
        var work = area.WorkArea;
        var scale = ScaleOf(area);
        // The floating frame still reserves invisible resize margins at each DPI.
        var frame = AppWindow.Size;
        var client = AppWindow.ClientSize;
        var w = Math.Min((int)Math.Ceiling(width * scale) + frame.Width - client.Width, work.Width);
        var h = Math.Min((int)Math.Ceiling(height * scale) + frame.Height - client.Height, work.Height);
        // Open to the other side when it does not fit, as a menu does, then keep it on the screen.
        var x = anchor.X + w > work.X + work.Width ? anchor.X - w : anchor.X;
        return new RectInt32(
            Math.Clamp(x, work.X, work.X + work.Width - w),
            Math.Clamp(anchor.Y, work.Y, work.Y + work.Height - h),
            w,
            h);
    }

    private static RectInt32 LibraryBounds(DisplayArea area)
    {
        var work = area.WorkArea;
        var scale = ScaleOf(area);
        var w = Math.Min((int)(1080 * scale), work.Width * 92 / 100);
        var h = Math.Min((int)(740 * scale), work.Height * 92 / 100);
        return new RectInt32(work.X + ((work.Width - w) / 2), work.Y + ((work.Height - h) / 2), w, h);
    }

    private static double ScaleOf(DisplayArea area) =>
        GetDpiForMonitor(Win32Interop.GetMonitorFromDisplayId(area.DisplayId), 0, out var dpi, out _) == 0
            ? dpi / 96.0
            : 1;

    /// <summary>Moves the window to its new bounds. A new call takes over from where the last one is.</summary>
    private void Resize(RectInt32 to, WindowShape? next = null)
    {
        _stopResize?.Invoke();
        if (next is { } shape)
        {
            var scale = GetDpiForWindow(_handle) / 96.0;
            var (width, height) = shape == WindowShape.Library
                ? _libraryFrame
                : ((AppWindow.Size.Width - AppWindow.ClientSize.Width) / scale,
                    (AppWindow.Size.Height - AppWindow.ClientSize.Height) / scale);
            _page.BeginResize(shape, to.Width / scale - width, to.Height / scale - height);
        }

        void Finish(bool completed)
        {
            if (completed && next == WindowShape.Library)
            {
                // Keep the floating frame until its last move, then reveal the caption buttons.
                UseLibraryFrame();
                // WinUI reports an intermediate client area while attaching the caption.
                // Release the destination layout only after that frame has been presented.
                var presented = false;
                void Settle(object? sender, object args)
                {
                    if (presented)
                    {
                        _stopResize?.Invoke();
                    }
                    presented = true;
                }
                _stopResize = () =>
                {
                    CompositionTarget.Rendering -= Settle;
                    _stopResize = null;
                    _page.EndResize();
                };
                CompositionTarget.Rendering += Settle;
                return;
            }
            if (next is not null)
            {
                _page.EndResize();
            }
        }

        if (!Motion.Enabled)
        {
            AppWindow.MoveAndResize(to);
            Finish(true);
            return;
        }

        var from = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        var clock = new Stopwatch();
        EventHandler<object> step = null!;
        step = (_, _) =>
        {
            // Present the new content at its anchor once before the frame starts moving.
            if (!clock.IsRunning)
            {
                clock.Start();
                return;
            }

            var t = Math.Min(1, clock.Elapsed.TotalMilliseconds / 220);
            var eased = 1 - Math.Pow(1 - t, 3);
            int Between(int a, int b) => (int)Math.Round(a + ((b - a) * eased));
            AppWindow.MoveAndResize(new RectInt32(
                Between(from.X, to.X), Between(from.Y, to.Y), Between(from.Width, to.Width), Between(from.Height, to.Height)));
            if (t >= 1)
            {
                Stop(true);
            }
        };
        void Stop(bool completed)
        {
            CompositionTarget.Rendering -= step;
            _stopResize = null;
            Finish(completed);
        }
        _stopResize = () => Stop(false);
        CompositionTarget.Rendering += step;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial int GetWindowLongW(nint window, int index);

    [LibraryImport("user32.dll")]
    private static partial int SetWindowLongW(nint window, int index, int value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PointInt32 point);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);
}
