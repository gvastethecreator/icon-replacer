using IconReplacer.AppModel;
using IconReplacer.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.Activation;

namespace IconReplacer.App;

public partial class App : Application
{
    // The next right click opens at once while the process is still here.
    private static readonly TimeSpan StayReady = TimeSpan.FromMinutes(10);

    private static readonly List<IconWindow> Windows = [];
    private static DispatcherQueueTimer? _exitTimer;

    public static IconLibraryPaths Paths { get; protected set; } = null!;

    public static Preferences Preferences { get; protected set; } = new();

    public static event Action? PreferencesChanged;

    public App()
    {
        InitializeComponent();
    }

    public static void Update(Func<Preferences, Preferences> change)
    {
        Preferences = change(Preferences);
        Preferences.Save(Paths);
        Text.Current.Spanish = Preferences.Spanish;
        PreferencesChanged?.Invoke();
    }

    /// <summary>Runs on a worker thread, before the first listing.</summary>
    public static void MarkStartersOffered()
    {
        Preferences = Preferences with { StarterIconsOffered = true };
        Preferences.Save(Paths);
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        var paths = IconLibraryPaths.FromEnvironment();
        Paths = paths.Value ?? throw new InvalidOperationException(paths.Error.Message);
        Preferences = Preferences.Load(Paths);
        Text.Current.Spanish = Preferences.Spanish;

        var queue = DispatcherQueue.GetForCurrentThread();
        AppInstance.GetCurrent().Activated += (_, activation) =>
        {
            var commandLine = (activation.Data as ILaunchActivatedEventArgs)?.Arguments ?? string.Empty;
            queue.TryEnqueue(() => Open(SplitCommandLine(commandLine)));
        };
        Open(Environment.GetCommandLineArgs());
    }

    private static void Open(IReadOnlyList<string> commandLine)
    {
        _exitTimer?.Stop();
        // The command line can start with the path of the program.
        var verb = commandLine.ToList().FindIndex(argument =>
            string.Equals(argument, ChangeIconRequest.VerbName, StringComparison.OrdinalIgnoreCase));
        if (verb < 0)
        {
            WindowFor(WindowShape.Library).ShowLibrary();
            return;
        }

        var request = ChangeIconRequest.Parse(commandLine.Skip(verb).ToArray());
        WindowFor(WindowShape.Panel).ShowPanel(
            request.Value ?? new ChangeIconRequest([], new[] { request.Error }, null, null));
    }

    private static IconWindow WindowFor(WindowShape shape)
    {
        var wantsLibrary = shape == WindowShape.Library;
        var window = Windows.Find(open => open.IsShown && (wantsLibrary
            ? open.Shape == WindowShape.Library
            : open.Shape != WindowShape.Library && open.CanReuse))
            ?? Windows.Find(open => !open.IsShown && open.CanReuse);
        if (window is null)
        {
            window = new IconWindow();
            window.Hidden += OnWindowHidden;
            Windows.Add(window);
        }

        return window;
    }

    private static void OnWindowHidden()
    {
        if (Windows.Exists(window => window.IsShown))
        {
            return;
        }

        if (_exitTimer is null)
        {
            _exitTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
            _exitTimer.Interval = StayReady;
            _exitTimer.IsRepeating = false;
            _exitTimer.Tick += (_, _) => Current.Exit();
        }

        _exitTimer.Start();
    }

    private static string[] SplitCommandLine(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return [];
        }

        var list = CommandLineToArgvW(commandLine, out var count);
        if (list == 0)
        {
            return [];
        }

        try
        {
            return Enumerable.Range(0, count)
                .Select(index => Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, index * nint.Size)) ?? string.Empty)
                .ToArray();
        }
        finally
        {
            LocalFree(list);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CommandLineToArgvW(string commandLine, out int count);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
