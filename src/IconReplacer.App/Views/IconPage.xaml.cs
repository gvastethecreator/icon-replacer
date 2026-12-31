using System.Diagnostics;
using IconReplacer.AppModel;
using IconReplacer.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace IconReplacer.App.Views;

public sealed partial class IconPage : Page
{
    private const double PanelIconSize = 48;
    private const double WideLayout = 660;

    private readonly IconThumbnailCache _thumbnails = new();
    private ImageSource? _currentPicture;
    private ImageSource? _originalPicture;
    private WindowShape _shape = WindowShape.Library;
    private IReadOnlyList<ShelfIcon> _dragged = [];
    private Func<string, Task<IconReplacerError>>? _useName;
    private string _currentName = string.Empty;
    private bool _dropAddsIcons;
    private bool _dialogOpen;
    private bool _picking;
    private bool _overBar;
    private int _loadVersion;
    private bool _syncingChoices;
    private bool? _filledInSpanish;
    private int _pictureLoads;
    private long _lastLoad;
    private double _scale;

    public IconPage()
    {
        InitializeComponent();
        IconGrid.ItemsSource = Model.PanelTiles;
        // These rows already enter as a unit. A second animation clips the labels.
        foreach (var list in new[] { Chips, CollectionsList, ThemeChoice, LanguageChoice, ChangesList })
        {
            list.ItemContainerTransitions = [];
        }
        // The slider reports its first value while the page is still being built.
        SizeSlider.ValueChanged += SizeSlider_ValueChanged;
        VersionText.Text = T.Version(GitHubReleaseUpdateService.FormatVersion(AppVersion));
        SourceLink.NavigateUri = GitHubReleaseUpdateService.ProjectUri;
        Model.PropertyChanged += (_, change) =>
        {
            switch (change.PropertyName)
            {
                case nameof(IconPageModel.Notice):
                    ShowNotice();
                    break;
                case nameof(IconPageModel.Targets):
                    UseMode();
                    _ = LoadPicturesAsync();
                    break;
                case nameof(IconPageModel.Selection):
                    ShowSelection();
                    break;
                case nameof(IconPageModel.Sections):
                    RefreshWall();
                    break;
            }
        };
        Root.SizeChanged += (_, _) => Arrange();
        ActualThemeChanged += (_, _) => RefreshWall();
        TargetArea.SizeChanged += (_, _) => PlaceSearch();
        Root.CharacterReceived += Root_CharacterReceived;
        Loaded += (_, _) => XamlRoot.Changed += RootChanged;
        Unloaded += (_, _) =>
        {
            if (XamlRoot is { } root)
            {
                root.Changed -= RootChanged;
            }
        };
        App.PreferencesChanged += UsePreferences;
        UsePreferences();
    }

    public event Action? CloseRequested;

    public event Action? EnlargeRequested;

    public event Action? ShrinkRequested;

    /// <summary>A change was made from the panel, so only the way back has to stay on screen.</summary>
    public event Action? ChangeFinished;

    public IconPageModel Model { get; } = new();

    public Text T => Text.Current;

    public UIElement DragArea => DragSurface;

    public bool PointerIsOver { get; private set; }

    public bool HoldOpen => _dialogOpen || _picking || Model.IsBusy;

    private static Version AppVersion
    {
        get
        {
            try
            {
                var version = Package.Current.Id.Version;
                return new Version(version.Major, version.Minor, version.Build, version.Revision);
            }
            catch (InvalidOperationException)
            {
                return typeof(IconPage).Assembly.GetName().Version ?? new Version(1, 0);
            }
        }
    }

    public Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Any(int count) => Show(count > 0);

    public Visibility None(int count) => Show(count == 0);

    public void Start(ChangeIconRequest request, WindowShape shape)
    {
        StopEditing();
        Model.Selection = [];
        ChangesButton.IsChecked = false;
        SettingsButton.IsChecked = false;
        ShowView(null);
        SetShape(shape);
        Model.Start(request);
        _ = LoadAsync();

        var delay = 0;
        foreach (var element in new UIElement[] { TargetPicture, TargetWords, SearchRow, Chips, IconGrid })
        {
            Motion.Enter(element, delay: delay);
            delay += 25;
        }
    }

    private double LayoutWidth => double.IsNaN(Root.Width) ? Root.ActualWidth : Root.Width;

    // During a resize only the native frame moves. Lay out the destination once at its final size.
    public void BeginResize(WindowShape shape, double width, double height)
    {
        Root.HorizontalAlignment = HorizontalAlignment.Left;
        Root.VerticalAlignment = VerticalAlignment.Top;
        Root.Width = width;
        Root.Height = height;
        SetShape(shape);
        if (shape == WindowShape.Library)
        {
            WallViewport.Width = width - CollectionsColumn.Width.Value;
        }
        FocusSearch();
    }

    public void EndResize()
    {
        WallViewport.Width = double.NaN;
        Root.Width = double.NaN;
        Root.Height = double.NaN;
        Root.HorizontalAlignment = HorizontalAlignment.Stretch;
        Root.VerticalAlignment = VerticalAlignment.Stretch;
    }

    public void SetShape(WindowShape shape)
    {
        _shape = shape;
        var library = shape == WindowShape.Library;
        var bar = shape == WindowShape.Bar;
        Header.Visibility = Show(!bar);
        SearchRow.Visibility = Show(!bar);
        IconGrid.Visibility = Show(shape == WindowShape.Panel);
        WallViewport.Visibility = Show(library);
        var picture = library ? 40 : 48;
        TargetPicture.Width = TargetPicture.Height = picture;
        SecondPicture.Width = SecondPicture.Height = picture * 0.92;
        ThirdPicture.Width = ThirdPicture.Height = picture * 0.84;
        Header.MinHeight = library ? 56 : 64;
        Header.Padding = library ? new Thickness(12, 4, 8, 4) : new Thickness(12, 8, 8, 4);
        if (!library)
        {
            Model.Selection = [];
        }
        ImportButton.Visibility = Show(library);
        SettingsButton.Visibility = Show(library);
        ClearTargets.Visibility = Show(library);
        EnlargeButton.Visibility = Show(!library);
        CloseButton.Visibility = Show(!library);
        // Room for the three caption buttons of a normal window.
        CaptionColumn.Width = new GridLength(library ? 140 : 0);
        Bar.Margin = new Thickness(bar ? 0 : 12);
        Bar.CornerRadius = new CornerRadius(bar ? 0 : 12);
        Bar.Width = double.NaN;
        Bar.HorizontalAlignment = bar ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        // Keep the controls at the landing point while the bottom edge moves up.
        Root.Background = bar ? Bar.Background : null;
        Bar.VerticalAlignment = bar ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        Bar.MaxWidth = bar ? double.PositiveInfinity : 460;
        BarText.TextWrapping = bar && !HasProblem ? TextWrapping.NoWrap : TextWrapping.Wrap;
        if (shape == WindowShape.Panel && Model.Manages)
        {
            Model.Search = string.Empty;
            Model.Collection = null;
            _jump = null;
        }
        UseMode();
        Model.Manages = library;
        if (shape == WindowShape.Panel && Model.PanelTiles.Count > 0)
        {
            IconGrid.ScrollIntoView(Model.PanelTiles[0], ScrollIntoViewAlignment.Leading);
        }
    }

    /// <summary>With a folder chosen, a click changes its icon. Without one, the library window selects icons.</summary>
    private void UseMode()
    {
        ShrinkButton.Visibility = Show(_shape == WindowShape.Library && Model.HasTarget);
        if (!Organizes)
        {
            Model.Selection = [];
        }
        Arrange();
    }

    private bool Organizes => _shape == WindowShape.Library && Model.Targets.Count == 0;

    public bool HasProblem => Model.Notice is { IsProblem: true };

    /// <summary>Leaves only the undo bar and returns the size it needs.</summary>
    public Size ShowBar()
    {
        SetShape(WindowShape.Bar);
        ShowNotice();
        Bar.Measure(new Size(420, double.PositiveInfinity));
        // Leave room for the last fractional pixel when the window rounds to physical pixels.
        var width = Math.Clamp(Math.Ceiling(Bar.DesiredSize.Width) + 1, 260, 420);
        Bar.Measure(new Size(width, double.PositiveInfinity));
        var height = Math.Max(56, Bar.DesiredSize.Height);
        Bar.Width = width;
        Root.UpdateLayout();
        (Model.Notice?.CanUndo == true ? UndoButton : BarClose).Focus(FocusState.Programmatic);
        return new Size(width, height);
    }

    public void FocusSearch() => SearchBox.Focus(FocusState.Programmatic);

    public void WindowActivated()
    {
        // Files may have changed while another window was in front.
        if (_shape == WindowShape.Library && !Model.IsBusy && Stopwatch.GetElapsedTime(_lastLoad).TotalSeconds > 2)
        {
            _ = LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        var version = ++_loadVersion;
        _lastLoad = Stopwatch.GetTimestamp();
        LoadingCells.Visibility = Visibility.Collapsed;
        var loading = Model.LoadAsync();
        if (_shape == WindowShape.Panel && !Model.IsLoaded && !loading.IsCompleted)
        {
            await Task.WhenAny(loading, Task.Delay(150));
            if (version == _loadVersion && _shape == WindowShape.Panel && !loading.IsCompleted)
            {
                LoadingCells.Visibility = Visibility.Visible;
            }
        }
        await loading;
        if (version != _loadVersion)
        {
            return;
        }

        LoadingCells.Visibility = Visibility.Collapsed;
        await LoadPicturesAsync();
    }

    private void LoadingCells_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        LoadingCells.Children.Clear();
        if (e.NewSize.Width <= 0 || IconGrid.ItemsPanelRoot is not ItemsWrapGrid panel ||
            !(panel.ItemWidth > 0 && panel.ItemHeight > 0))
        {
            return;
        }

        var padding = IconGrid.Padding;
        for (var y = 0d; y + panel.ItemHeight <= e.NewSize.Height; y += panel.ItemHeight)
        {
            for (var x = padding.Left; x + panel.ItemWidth <= e.NewSize.Width - padding.Right; x += panel.ItemWidth)
            {
                var cell = new Border
                {
                    Background = (Brush)Application.Current.Resources["FieldBrush"],
                    CornerRadius = new CornerRadius(8),
                    Width = PanelIconSize,
                    Height = PanelIconSize
                };
                Canvas.SetLeft(cell, x + (panel.ItemWidth - PanelIconSize) / 2);
                Canvas.SetTop(cell, y + (panel.ItemHeight - PanelIconSize) / 2);
                LoadingCells.Children.Add(cell);
            }
        }
    }

    private void UsePreferences()
    {
        var preferences = App.Preferences;
        RequestedTheme = preferences.ThemeChoice switch
        {
            AppThemePreference.Light => ElementTheme.Light,
            AppThemePreference.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        VersionText.Text = T.Version(GitHubReleaseUpdateService.FormatVersion(AppVersion));
        _syncingChoices = true;
        ThemeChoice.SelectedIndex = (int)preferences.ThemeChoice;
        LanguageChoice.SelectedIndex = preferences.Spanish ? 1 : 0;
        SizeSlider.Value = Math.Clamp(preferences.IconSize, SizeSlider.Minimum, SizeSlider.Maximum);
        _syncingChoices = false;
        if (Model.IsLoaded && _filledInSpanish != preferences.Spanish)
        {
            _filledInSpanish = preferences.Spanish;
            Model.Refill();
            if (Model.Notice is { } notice)
            {
                SetNoticeText(notice);
            }
        }

        Arrange();
    }

    /// <summary>A wide library lists the collections at the side. Everything narrower shows them as a row.</summary>
    private void Arrange()
    {
        var wide = _shape == WindowShape.Library && LayoutWidth >= WideLayout;
        CollectionsList.Visibility = Show(wide);
        Splitter.Visibility = Show(wide);
        SizeSlider.Visibility = Show(wide);
        Chips.Visibility = Show(!wide && _shape != WindowShape.Bar);
        CollectionsColumn.Width = new GridLength(wide ? CollectionsWidth(App.Preferences.CollectionsWidth) : 0);
        TargetWords.MaxWidth = _shape == WindowShape.Library
            ? Math.Clamp(LayoutWidth - (wide ? 550 : 428), 44, 180)
            : Math.Max(80, LayoutWidth - 200);
        TargetArea.ColumnSpacing = _shape == WindowShape.Library && !wide ? 4 : 12;
        var previousRow = Grid.GetRow(SearchRow);
        var start = IsLoaded ? SearchRow.TransformToVisual(Root).TransformPoint(default) : default;
        PlaceSearch();
        if (IsLoaded && previousRow != Grid.GetRow(SearchRow) && SearchRow.Visibility == Visibility.Visible)
        {
            SearchRow.LayoutUpdated += Travel;
            void Travel(object? sender, object e)
            {
                SearchRow.LayoutUpdated -= Travel;
                var end = SearchRow.TransformToVisual(Root).TransformPoint(default);
                Motion.Travel(SearchRow, start.X - end.X, start.Y - end.Y);
            }
        }
        ArrangeCells();
    }

    private void PlaceSearch()
    {
        var wide = _shape == WindowShape.Library && LayoutWidth >= WideLayout;
        var left = Model.HasTarget ? TargetArea.ActualWidth + 24 : 12;
        Grid.SetRow(SearchRow, wide ? 0 : 1);
        Grid.SetColumn(SearchRow, 0);
        Grid.SetColumnSpan(SearchRow, 2);
        SearchRow.HorizontalAlignment = wide ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        SearchRow.Width = wide ? Math.Clamp(LayoutWidth - left - (Model.HasTarget ? 438 : 400), 72, 420) : double.NaN;
        SearchRow.Margin = wide ? new Thickness(left, 0, 0, 0) : new Thickness(12, 4, 12, 8);
    }

    private static double CollectionsWidth(double width) => Math.Clamp(width, 160, 380);

    private void ArrangeCells()
    {
        if (IconGrid.ItemsPanelRoot is not ItemsWrapGrid panel)
        {
            return;
        }

        var available = IconGrid.ActualWidth - IconGrid.Padding.Left - IconGrid.Padding.Right - 1;
        if (available <= 0)
        {
            return;
        }

        const double wanted = PanelIconSize + 16;
        var cell = Math.Floor(available / Math.Max(1, Math.Floor(available / wanted)));
        panel.ItemWidth = cell;
        panel.ItemHeight = Math.Min(cell, wanted + 16);
    }

    private void RootChanged(XamlRoot root, XamlRootChangedEventArgs args)
    {
        if (root.RasterizationScale == _scale)
        {
            return;
        }

        _scale = root.RasterizationScale;
        RefreshWall();
        RefreshThumbnails();
    }

    private void RefreshThumbnails()
    {
        if (IconGrid.ItemsPanelRoot is ItemsWrapGrid panel)
        {
            foreach (var container in panel.Children.OfType<GridViewItem>())
            {
                if (container.ContentTemplateRoot is Grid cell && cell.Children[0] is Image image)
                {
                    _ = LoadIconAsync(image);
                }
            }
        }
    }

    private void IconGrid_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangeCells();

    // Choosing an icon

    private async void IconGrid_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is IconTile tile)
        {
            await PickAsync(tile);
        }
    }

    private async Task PickAsync(IconTile tile)
    {
        if (HoldOpen || !Model.CanPick)
        {
            return;
        }

        if (tile.Icon is { IsDamaged: true } damaged)
        {
            Model.Notice = new Notice(() => T.Problem(ErrorCode.InvalidIcon), () => Path.GetFileName(damaged.FullPath), true, false);
            return;
        }

        if (Model.Targets.Count == 0)
        {
            await ChooseTargetsAsync();
            if (Model.Targets.Count == 0)
            {
                return;
            }

            UpdateLayout();
        }

        _picking = true;
        try
        {
            await ApplyChoiceAsync(tile);
        }
        finally
        {
            _picking = false;
        }
    }

    private async Task ApplyChoiceAsync(IconTile tile)
    {
        var picture = await PictureOfAsync(tile);
        if (_shape == WindowShape.Library && _cells.TryGetValue(tile.Id, out var source))
        {
            Motion.Fly(source.Picture, TargetPicture);
        }
        else if (IconGrid.ContainerFromItem(tile) is GridViewItem { ContentTemplateRoot: UIElement cell })
        {
            Motion.Fly(cell, TargetPicture);
        }

        Peek(tile.Name, picture);
        var landing = Task.Delay(Motion.Enabled ? 180 : 0);
        await Model.ApplyAsync(tile);
        if (_shape == WindowShape.Panel && Model.Notice is { CanUndo: true })
        {
            BarPicture.Source = picture;
            await landing;
            ChangeFinished?.Invoke();
        }
        else
        {
            await LoadPicturesAsync();
        }
    }

    private async Task UndoAsync()
    {
        if (!Model.CanUndo)
        {
            return;
        }

        await Model.UndoAsync();
        await LoadPicturesAsync();
        if (_shape == WindowShape.Bar && HasProblem)
        {
            ChangeFinished?.Invoke();
        }
        if (_shape == WindowShape.Bar && Model.Notice is not { IsProblem: true })
        {
            CloseRequested?.Invoke();
        }
    }

    // The picture in the header: what the item has now, or the icon under the pointer.

    private async Task LoadPicturesAsync()
    {
        var load = ++_pictureLoads;
        var currentTask = Task.WhenAll(Model.Targets.Take(3).Select(ShellIcons.CurrentAsync));
        var original = Model.FirstChange is { } change
            ? await ShellIcons.OriginalAsync(change.Target, change)
            : null;
        var current = await currentTask;
        if (load != _pictureLoads)
        {
            return;
        }

        _currentPicture = current.FirstOrDefault();
        SecondPicture.Source = current.ElementAtOrDefault(1);
        ThirdPicture.Source = current.ElementAtOrDefault(2);
        _originalPicture = original;
        Peek(null, null);
        if (Model.Tiles.FirstOrDefault() is { IsOriginal: true } tile &&
            IconGrid.ContainerFromItem(tile) is GridViewItem { ContentTemplateRoot: Grid cell })
        {
            await LoadIconAsync((Image)cell.Children[0]);
        }
    }

    private async Task<ImageSource?> PictureOfAsync(IconTile tile) => tile.IsOriginal
        ? _originalPicture
        : await _thumbnails.GetAsync(tile.Path, PixelsFor(TargetPicture));

    private void Peek(string? name, ImageSource? picture)
    {
        PeekName.Text = name ?? Model.TargetPlace;
        SecondPicture.Visibility = ThirdPicture.Visibility = Show(name is null);
        var next = picture ?? _currentPicture;
        if (ReferenceEquals(PictureAbove.Source, next))
        {
            return;
        }

        PictureBelow.Source = PictureAbove.Source;
        PictureAbove.Source = next;
        Motion.FadeOut(PictureBelow);
        Motion.Enter(PictureAbove, fromY: 0, scale: 0.9f);
    }

    private async Task PeekAsync(IconTile tile)
    {
        if (Model.Targets.Count == 0 || Model.IsBusy)
        {
            return;
        }

        PeekName.Text = tile.Name;
        var picture = await PictureOfAsync(tile);
        if (PeekName.Text == tile.Name && !Model.IsBusy)
        {
            Peek(tile.Name, picture);
        }
    }

    private async void Tile_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is IconTile tile)
        {
            await PeekAsync(tile);
        }
    }

    private void IconGrid_PointerExited(object sender, PointerRoutedEventArgs e) => Peek(null, null);

    private async void IconGrid_GotFocus(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is GridViewItem { FocusState: FocusState.Keyboard, Content: IconTile tile })
        {
            await PeekAsync(tile);
        }
    }

    // Keyboard

    private async void SearchBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Down)
        {
            e.Handled = FocusCell(0);
        }
        else if (e.Key == VirtualKey.Enter && Model.Search.Trim().Length > 0 &&
            Model.Tiles.FirstOrDefault(tile => !tile.IsOriginal) is { } first)
        {
            e.Handled = true;
            if (Organizes)
            {
                Choose(first, false, false);
                FocusWall(0);
            }
            else
            {
                await PickAsync(first);
            }
        }
    }

    private void IconGrid_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Up &&
            e.OriginalSource is GridViewItem item &&
            IconGrid.ItemsPanelRoot is ItemsWrapGrid { ItemWidth: > 0 } panel &&
            e.KeyStatus.RepeatCount <= 1 &&
            IconGrid.IndexFromContainer(item) < Math.Floor(panel.ActualWidth / panel.ItemWidth))
        {
            SearchBox.Focus(FocusState.Keyboard);
            e.Handled = true;
        }
        else if (Model.Selection.Count > 0 && e.Key is (VirtualKey.Enter or VirtualKey.Delete or VirtualKey.F2))
        {
            e.Handled = true;
            switch (e.Key)
            {
                case VirtualKey.Enter:
                    Use_Click(sender, e);
                    break;
                case VirtualKey.Delete:
                    Delete_Click(sender, e);
                    break;
                default:
                    Rename_Click(sender, e);
                    break;
            }
        }
    }

    private bool FocusCell(int index) =>
        _shape == WindowShape.Library ? FocusWall(index) :
        IconGrid.ContainerFromIndex(index) is GridViewItem cell && cell.Focus(FocusState.Keyboard);

    private void Search_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ShowView(null);
        SearchBox.Focus(FocusState.Keyboard);
        SearchBox.SelectAll();
    }

    private async void Import_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ImportAsync();
    }

    private async void Undo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        // Typing in the search box keeps its own undo.
        if (NameEditor.Visibility == Visibility.Visible || SearchBox.FocusState != FocusState.Unfocused && SearchBox.CanUndo)
        {
            return;
        }

        args.Handled = Model.CanUndo;
        await UndoAsync();
    }

    private async void Refresh_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await LoadAsync();
    }

    private void Escape_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_boxStart is not null)
        {
            Model.Selection = _beforeBox;
            Wall.ReleasePointerCaptures();
        }
        else if (NameEditor.Visibility == Visibility.Visible)
        {
            StopEditing();
        }
        else if (ChangesView.Visibility == Visibility.Visible)
        {
            ShowView(null);
            ChangesButton.Focus(FocusState.Keyboard);
        }
        else if (SettingsView.Visibility == Visibility.Visible)
        {
            ShowView(null);
            SettingsButton.Focus(FocusState.Keyboard);
        }
        else if (Model.Selection.Count > 0)
        {
            Model.Selection = [];
        }
        else if (_shape == WindowShape.Library && Model.Notice is not null)
        {
            Model.Notice = null;
        }
        else if (_shape != WindowShape.Bar && Model.Search.Length > 0)
        {
            Model.Search = string.Empty;
        }
        else if (_shape != WindowShape.Library)
        {
            CloseRequested?.Invoke();
        }
        else if (Model.Targets.Count > 0)
        {
            Model.ClearTargets();
        }
    }

    // Views

    private void ShowView(FrameworkElement? view)
    {
        foreach (var each in new FrameworkElement[] { ChangesView, SettingsView })
        {
            var shown = ReferenceEquals(each, view);
            if (shown && each.Visibility == Visibility.Collapsed)
            {
                each.Visibility = Visibility.Visible;
                if (ReferenceEquals(each, SettingsView))
                {
                    foreach (var row in SettingsRows.Children)
                    {
                        Motion.Enter(row);
                    }
                }
                else
                {
                    ChangesList.UpdateLayout();
                    if (ChangesList.ItemsPanelRoot is { } panel)
                    {
                        foreach (var row in panel.Children)
                        {
                            Motion.Enter(row);
                        }
                    }
                }
            }
            else if (!shown)
            {
                each.Visibility = Visibility.Collapsed;
            }
        }

        ChangesButton.IsChecked = ReferenceEquals(view, ChangesView);
        SettingsButton.IsChecked = ReferenceEquals(view, SettingsView);
    }

    private void ChangesButton_Click(object sender, RoutedEventArgs e) =>
        ShowView(ChangesButton.IsChecked == true ? ChangesView : null);

    private void SettingsButton_Click(object sender, RoutedEventArgs e) =>
        ShowView(SettingsButton.IsChecked == true ? SettingsView : null);

    private void Shrink_Click(object sender, RoutedEventArgs e)
    {
        ShowView(null);
        ShrinkRequested?.Invoke();
    }

    private void Enlarge_Click(object sender, RoutedEventArgs e) => EnlargeRequested?.Invoke();

    private void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private void SetNoticeText(Notice notice)
    {
        BarText.Text = notice.Message();
        var detail = notice.Detail?.Invoke() ?? string.Empty;
        BarReason.Text = detail.Split('\n', 2)[0];
        BarReason.Visibility = Show(detail.Length > 0);
        ToolTipService.SetToolTip(BarText, detail.Length > 0 ? detail : BarText.Text);
    }

    private void ShowNotice()
    {
        if (Model.Notice is not { } notice || (_shape == WindowShape.Panel && _picking && notice.CanUndo))
        {
            _overBar = false;
            Bar.Visibility = Visibility.Collapsed;
            return;
        }

        PlaceBar();
        if (_shape == WindowShape.Library && !notice.IsProblem)
        {
            _ = ExpireNoticeAsync(notice);
        }
        SetNoticeText(notice);
        BarProblem.Visibility = Show(notice.IsProblem);
        BarPicture.Visibility = Show(!notice.IsProblem && notice.CanUndo && Model.Targets.Count > 0);
        if (_shape != WindowShape.Bar)
        {
            BarPicture.Source = PictureAbove.Source;
        }
        UndoButton.Visibility = Show(notice.CanUndo);
        if (Bar.Visibility == Visibility.Collapsed)
        {
            Bar.Visibility = Visibility.Visible;
            if (_shape != WindowShape.Bar)
            {
                Motion.Enter(Bar);
            }
        }
        else
        {
            Motion.Enter(BarText, fromY: 0);
        }
    }

    private void Bar_PointerEntered(object sender, PointerRoutedEventArgs e) => _overBar = true;

    private void Bar_PointerExited(object sender, PointerRoutedEventArgs e) => _overBar = false;

    private async Task ExpireNoticeAsync(Notice notice)
    {
        var remaining = TimeSpan.FromSeconds(8);
        while (remaining > TimeSpan.Zero && ReferenceEquals(Model.Notice, notice))
        {
            var start = Stopwatch.GetTimestamp();
            await Task.Delay(200);
            if (!_overBar && UndoButton.FocusState == FocusState.Unfocused && BarClose.FocusState == FocusState.Unfocused)
            {
                remaining -= Stopwatch.GetElapsedTime(start);
            }
        }

        if (ReferenceEquals(Model.Notice, notice))
        {
            Model.Notice = null;
        }
    }

    private void BarClose_Click(object sender, RoutedEventArgs e)
    {
        if (_shape == WindowShape.Bar)
        {
            CloseRequested?.Invoke();
        }
        else
        {
            Model.Notice = null;
        }
    }

    private async void Undo_Click(object sender, RoutedEventArgs e) => await UndoAsync();

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is ChangeRow row)
        {
            await Model.RestoreAsync(row);
            await LoadPicturesAsync();
        }
    }

    private void Root_PointerEntered(object sender, PointerRoutedEventArgs e) => PointerIsOver = true;

    private void Root_PointerExited(object sender, PointerRoutedEventArgs e) => PointerIsOver = false;

    // Collections

    private void Collections_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Two lists show the same collections. Ignore the empty moment while one gets new items.
        if (sender is ListView { Visibility: Visibility.Visible, SelectedItem: CollectionItem collection } list)
        {
            if (!Model.Manages)
            {
                Model.Collection = collection;
            }
            list.ScrollIntoView(collection);
        }
    }

    private void Chips_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (FindChild<ScrollViewer>(Chips) is { } scroller)
        {
            scroller.ChangeView(
                scroller.HorizontalOffset - e.GetCurrentPoint(Chips).Properties.MouseWheelDelta, null, null);
            e.Handled = true;
        }
    }

    private void Splitter_DragDelta(object sender, DragDeltaEventArgs e) =>
        CollectionsColumn.Width = new GridLength(CollectionsWidth(CollectionsColumn.Width.Value + e.HorizontalChange));

    private void Splitter_DragCompleted(object sender, DragCompletedEventArgs e) => SaveCollectionsWidth();

    private void Splitter_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Left or VirtualKey.Right)
        {
            var step = e.Key == VirtualKey.Left ? -16 : 16;
            CollectionsColumn.Width = new GridLength(CollectionsWidth(CollectionsColumn.Width.Value + step));
            SaveCollectionsWidth();
            e.Handled = true;
        }
    }

    private void SaveCollectionsWidth()
    {
        var width = CollectionsColumn.Width.Value;
        App.Update(preferences => preferences with { CollectionsWidth = width });
    }

    private void SizeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        LayOutWall();
        if (!_syncingChoices)
        {
            App.Update(preferences => preferences with { IconSize = e.NewValue });
        }
    }

    private void IconGrid_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        _jump = null;
        if (_shape == WindowShape.Library && e.KeyModifiers == VirtualKeyModifiers.Control)
        {
            SizeSlider.Value += Math.Sign(e.GetCurrentPoint(IconGrid).Properties.MouseWheelDelta) * SizeSlider.StepFrequency;
            e.Handled = true;
        }
    }

    // Folders, files and settings

    private void ClearTargets_Click(object sender, RoutedEventArgs e)
    {
        Model.ClearTargets();
        FocusSearch();
    }

    private async Task ChooseTargetsAsync()
    {
        var folders = await WithDialogAsync(async () =>
        {
            var picker = new FolderPicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
            {
                CommitButtonText = T.ChooseFolder
            };
            return (await picker.PickMultipleFoldersAsync()).Select(folder => folder.Path).ToArray();
        });
        if (folders.Length > 0)
        {
            Model.SetTargets(ChangeIconRequest.FromSelection(
                folders.Select(folder => new ShellSelectionItem(folder, IsDirectory: true))));
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e) => await ImportAsync();

    private async void ImportFolder_Click(object sender, RoutedEventArgs e) => await ImportFolderAsync();

    private async void ImportFolder_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ImportFolderAsync();
    }

    private async Task ImportAsync() => await Model.ImportAsync(await WithDialogAsync(async () =>
    {
        var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
        {
            CommitButtonText = T.AddIcons
        };
        picker.FileTypeFilter.Add(".ico");
        return (await picker.PickMultipleFilesAsync()).Select(file => file.Path).ToArray();
    }));

    private async Task ImportFolderAsync() => await Model.ImportAsync(await WithDialogAsync(async () =>
    {
        var picker = new FolderPicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
        {
            CommitButtonText = T.AddFolder
        };
        return (await picker.PickMultipleFoldersAsync()).Select(folder => folder.Path).ToArray();
    }));

    private async Task<string[]> WithDialogAsync(Func<Task<string[]>> pick)
    {
        if (_dialogOpen)
        {
            return [];
        }

        _dialogOpen = true;
        try
        {
            return await pick();
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            Model.Notice = new Notice(() => T.Problem(ErrorCode.Unknown), () => ex.Message, IsProblem: true, CanUndo: false);
            return [];
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private async void Starters_Click(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, SettingsStartersButton))
        {
            ShowView(null);
            SettingsButton.Focus(FocusState.Keyboard);
        }
        await Model.AddStartersAsync();
    }

    private async void OpenLibrary_Click(object sender, RoutedEventArgs e) =>
        await Launcher.LaunchFolderPathAsync(App.Paths.LibraryRoot);

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (Model.DownloadUri is { } uri)
        {
            await Launcher.LaunchUriAsync(uri);
            return;
        }

        CheckUpdatesButton.IsEnabled = false;
        try
        {
            await Model.CheckUpdatesAsync(AppVersion);
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void ThemeChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncingChoices && ThemeChoice.SelectedIndex >= 0)
        {
            var theme = ((AppThemePreference)ThemeChoice.SelectedIndex).ToString();
            App.Update(preferences => preferences with { Theme = theme });
        }
    }

    private void LanguageChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncingChoices && LanguageChoice.SelectedIndex >= 0)
        {
            var language = LanguageChoice.SelectedIndex == 1 ? "es" : "en";
            App.Update(preferences => preferences with { Language = language });
        }
    }

    // Dropping. Icon files are added. Folders and shortcuts get the icon they are dropped on, or wait for one.
    // While the window organizes, a folder that holds icons is a collection to add.

    private async void Root_DragEnter(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var paths = await PathsOf(e);
            _dropAddsIcons = await Task.Run(() => paths.Length > 0 && paths.All(AddsIcons));
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void Root_DragOver(object sender, DragEventArgs e) => AcceptFiles(e, _dropAddsIcons);

    private void Tile_DragOver(object sender, DragEventArgs e) => AcceptFiles(e, _dropAddsIcons);

    private void AcceptFiles(DragEventArgs e, bool adds)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = adds ? T.AddIcons : T.ChangeIcon;
            e.Handled = true;
        }
    }

    private async void Root_Drop(object sender, DragEventArgs e) => await DropAsync(e, null);

    private async void Tile_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        await DropAsync(e, ((FrameworkElement)sender).DataContext as IconTile);
    }

    private async Task DropAsync(DragEventArgs e, IconTile? tile, string? folder = null)
    {
        var paths = await PathsOf(e);
        var icons = await Task.Run(() => paths.Where(AddsIcons).ToArray());
        await Model.ImportAsync(icons, folder);
        var targets = ChangeIconRequest.FromSelection(paths.Except(icons).Select(path => new ShellSelectionItem(path)));
        if (targets.Targets.Count + targets.Rejected.Count == 0)
        {
            return;
        }

        Model.SetTargets(targets);
        if (tile is { IsOriginal: false } && targets.Targets.Count > 0)
        {
            await PickAsync(tile);
        }
    }

    private static async Task<string[]> PathsOf(DragEventArgs e) => e.DataView.Contains(StandardDataFormats.StorageItems)
        ? (await e.DataView.GetStorageItemsAsync()).Select(item => item.Path).Where(path => path.Length > 0).ToArray()
        : [];

    private bool AddsIcons(string path) =>
        string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase) ||
        (Directory.Exists(path) && Directory.EnumerateFiles(path, "*.ico", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System,
            IgnoreInaccessible = true
        }).Any());

    // Organizing the library

    private void ShowSelection()
    {
        var any = Model.Selection.Count > 0;
        UseButton.Visibility = Show(Model.Selection.Count == 1 && Model.SelectionIsSound);
        RenameButton.Visibility = Show(Model.Selection.Count == 1);
        UpdateSelectionPictures();
        if (any && SelectionBar.Visibility == Visibility.Collapsed)
        {
            SelectionBar.Visibility = Visibility.Visible;
            Motion.Enter(SelectionBar);
        }
        else if (!any)
        {
            SelectionBar.Visibility = Visibility.Collapsed;
        }

        PlaceBar();
    }

    /// <summary>The result sits above the actions for the selection when both are on screen.</summary>
    private void PlaceBar()
    {
        if (_shape != WindowShape.Bar)
        {
            Bar.HorizontalAlignment = _shape == WindowShape.Panel && HasProblem
                ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            Bar.Margin = new Thickness(12, 12, 12, Model.Selection.Count > 0 ? 80 : 12);
        }
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        Model.Selection = [];
        FocusWall(_cursor);
    }

    private async void Use_Click(object sender, RoutedEventArgs e)
    {
        if (Model.SelectionIsSound && Model.Selection.Count == 1 && Model.Tiles.FirstOrDefault(tile => tile.Icon == Model.Selection[0]) is { } tile)
        {
            await PickAsync(tile);
        }
    }

    private void Move_Click(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout();
        AddCollections(menu.Items, Model.Selection, copy: false);
        menu.ShowAt(MoveButton);
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (Model.Selection.Count == 1)
        {
            AskToRename(Model.Selection[0]);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e) => await DeleteSelectionAsync(Model.Selection);

    private async Task DeleteSelectionAsync(IReadOnlyList<ShelfIcon> icons)
    {
        await Model.DeleteAsync(icons);
        var kept = _slots.FindIndex(slot => slot.Tile.Icon is { } icon && Model.Selection.Contains(icon));
        FocusWall(kept >= 0 ? kept : _cursor);
    }

    private void AskToRename(ShelfIcon icon)
    {
        if (_cells.TryGetValue(icon.FullPath, out var cell))
        {
            var name = icon.IsDamaged ? Path.GetFileNameWithoutExtension(icon.FullPath) : T.IconName(icon);
            AskName(cell.Label, name, value => Model.RenameIconAsync(icon, value), cell.Button);
        }
    }

    private void Cell_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (sender is not Button { DataContext: IconTile { Icon: { } icon } tile } cell)
        {
            return;
        }

        if (Organizes && !Model.Selection.Contains(icon))
        {
            Model.Selection = new[] { icon };
        }

        IReadOnlyList<ShelfIcon> icons = Organizes ? Model.Selection : new[] { icon };
        var sound = icons.All(each => !each.IsDamaged);
        var menu = new MenuFlyout();
        if (icons.Count == 1 && sound)
        {
            menu.Items.Add(Item(T.UseIcon, "\uE8B7", async () => await PickAsync(tile), "Enter"));
        }

        if (sound)
        {
            var move = new MenuFlyoutSubItem { Text = T.MoveTo, Icon = new FontIcon { Glyph = "\uE8DE" } };
            AddCollections(move.Items, icons, copy: false);
            menu.Items.Add(move);
            var copy = new MenuFlyoutSubItem { Text = T.CopyTo, Icon = new FontIcon { Glyph = "\uE8C8" } };
            AddCollections(copy.Items, icons, copy: true);
            menu.Items.Add(copy);
        }

        if (icons.Count == 1)
        {
            menu.Items.Add(Item(T.Rename, "\uE8AC", () => AskToRename(icon), "F2"));
            if (sound)
            {
                menu.Items.Add(Item(T.ShowInFolder, "\uE838", () => ShowInFolder(icon.FullPath)));
            }
        }

        menu.Items.Add(Item(T.Delete, "\uE74D", async () => await DeleteSelectionAsync(icons), T.DeleteKey));
        ShowMenu(menu, cell, args);
    }

    private void AddCollections(IList<MenuFlyoutItemBase> items, IReadOnlyList<ShelfIcon> icons, bool copy)
    {
        foreach (var collection in Model.Collections.Where(collection => collection.CanEdit))
        {
            var item = Item(collection.Name, null, async () => await TransferAsync(icons, collection.Folder!, copy));
            item.IsEnabled = icons.Any(icon => icon.Collection != collection.Folder);
            items.Add(item);
        }

        items.Add(Item(T.NewCollection, "\uE710", async () => await CreateAndEditAsync(icons, copy)));
    }

    private void Index_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (!args.InRecycleQueue && args.Item is CollectionItem item)
        {
            args.ItemContainer.Margin = item.Gap;
        }
    }

    private void IndexName_Changed(FrameworkElement sender, object args)
    {
        var label = (TextBlock)sender;
        label.Style = label.DataContext is CollectionItem { Key: CollectionItem.New }
            ? (Style)Application.Current.Resources["QuietTextStyle"] : null;
    }

    private void Collections_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (_shape == WindowShape.Library &&
            FindItem<ListViewItem>(args.OriginalSource) is { Content: CollectionItem { Folder: not null } collection } row)
        {
            ShowMenu(CollectionMenu(collection, row), row, args);
        }
    }

    private async void Collections_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (FindItem<ListViewItem>(e.OriginalSource) is not { Content: CollectionItem { CanEdit: true } collection } row)
        {
            return;
        }

        if (e.Key == VirtualKey.F2)
        {
            e.Handled = true;
            AskToRename(collection, row);
        }
        else if (e.Key == VirtualKey.Delete)
        {
            e.Handled = true;
            await Model.DeleteCollectionAsync(collection);
        }
    }

    private MenuFlyout CollectionMenu(CollectionItem collection, FrameworkElement anchor)
    {
        var menu = new MenuFlyout();
        if (collection.CanEdit)
        {
            menu.Items.Add(Item(T.Rename, "\uE8AC", () => AskToRename(collection, anchor), "F2"));
        }

        menu.Items.Add(Item(T.OpenFolder, "\uE838", async () =>
            await Launcher.LaunchFolderPathAsync(Path.Combine(App.Paths.LibraryRoot, collection.Folder!))));
        if (collection.CanEdit)
        {
            menu.Items.Add(Item(T.Delete, "\uE74D", async () => await Model.DeleteCollectionAsync(collection), T.DeleteKey));
        }

        return menu;
    }

    private void AskToRename(CollectionItem collection, FrameworkElement anchor) =>
        AskName(anchor, collection.Name, name => Model.RenameCollectionAsync(collection, name));

    private async void NewCollection_Click(object sender, RoutedEventArgs e) =>
        await CreateAndEditAsync([], false);

    private async Task CreateAndEditAsync(IReadOnlyList<ShelfIcon> icons, bool copy)
    {
        if (Model.IsBusy)
        {
            return;
        }

        ShowView(null);
        Model.Search = string.Empty;
        var name = T.NewCollection;
        for (var i = 2; Model.Collections.Any(row => row.Folder is not null &&
            string.Equals(row.Name, name, StringComparison.CurrentCultureIgnoreCase)); i++)
        {
            name = $"{T.NewCollection} {i}";
        }

        var error = icons.Count == 0
            ? await Model.CreateCollectionAsync(name)
            : await TransferAsync(icons, name, copy, create: true);
        if (error.Code != ErrorCode.None)
        {
            Model.Notice = new Notice(() => T.Problem(error.Code), null, true, false);
            return;
        }

        WallViewport.UpdateLayout();
        JumpTo(name, immediate: true);
        WallViewport.UpdateLayout();
        if (_sections.FirstOrDefault(section => section.Row.Key == name) is { } created)
        {
            AskName((FrameworkElement)created.Heading.Children[0], name,
                next => Model.RenameCollectionAsync(created.Row, next, fresh: true));
        }
    }

    private void NewCollection_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_shape == WindowShape.Library)
        {
            args.Handled = true;
            NewCollection_Click(this, new RoutedEventArgs());
        }
    }

    /// <summary>Asks for a name beside what gets it. It stays open while the name cannot be used.</summary>
    private void AskName(FrameworkElement anchor, string current, Func<string, Task<IconReplacerError>> use, Button? cell = null)
    {
        _useName = use;
        _currentName = current;
        NameBox.Text = current;
        ProblemBox.Visibility = Visibility.Collapsed;
        // A menu may still be closing and would take the focus back.
        DispatcherQueue.TryEnqueue(() =>
        {
            var point = anchor.TransformToVisual(Root).TransformPoint(default);
            var icon = cell is not null;
            var width = Math.Min(icon ? cell!.ActualWidth - 12 : 280, ActualWidth);
            var left = icon ? cell!.TransformToVisual(Root).TransformPoint(default).X + 6 : point.X;
            NameBox.Width = width;
            NameBox.Height = icon ? 20 : 24;
            NameBox.FontSize = icon ? 12 : 14;
            NameBox.FontWeight = icon ? Microsoft.UI.Text.FontWeights.Normal : Microsoft.UI.Text.FontWeights.SemiBold;
            NameBox.TextAlignment = icon ? TextAlignment.Center : TextAlignment.Left;
            NameBox.Margin = new Thickness(Math.Clamp(left, 0, ActualWidth - width), 0, 0, 0);
            var top = point.Y + (anchor.ActualHeight - NameBox.Height) / 2;
            NameEditor.Width = ActualWidth;
            NameEditor.Margin = new Thickness(0, Math.Clamp(top, 0, Math.Max(0, ActualHeight - 60)), 0, 0);
            NameEditor.Visibility = Visibility.Visible;
            NameBox.Focus(FocusState.Programmatic);
            NameBox.SelectAll();
        });
    }

    private async void NameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || _useName is null || Model.IsBusy)
        {
            return;
        }

        e.Handled = true;
        var error = NameBox.Text.Trim() == _currentName && _currentName.Length > 0
            ? IconReplacerError.None
            : await _useName(NameBox.Text);
        if (error.Code == ErrorCode.None)
        {
            StopEditing();
            FocusWall(_cursor);
            return;
        }

        NameBox.Focus(FocusState.Programmatic);
        NameBox.SelectAll();
        ShowNameProblem(error.Code);
    }

    private void ShowNameProblem(ErrorCode code)
    {
        NameProblem.Text = T.Problem(code);
        ProblemBox.Visibility = Visibility.Visible;
        ProblemBox.Margin = new Thickness(0, 4, 0, 0);
        ProblemBox.Measure(new Size(ActualWidth, double.PositiveInfinity));
        var center = NameBox.Margin.Left + NameBox.Width / 2;
        var width = Math.Min(ActualWidth, ProblemBox.DesiredSize.Width);
        ProblemBox.Margin = new Thickness(Math.Clamp(center - width / 2, 0, ActualWidth - width), 4, 0, 0);
    }

    private void StopEditing()
    {
        _useName = null;
        NameEditor.Visibility = Visibility.Collapsed;
    }

    private void NameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!Model.IsBusy && NameBox.FocusState == FocusState.Unfocused)
        {
            StopEditing();
        }
    }

    private static MenuFlyoutItem Item(string text, string? glyph, Action run, string? key = null)
    {
        var item = new MenuFlyoutItem { Text = text };
        if (glyph is not null)
        {
            item.Icon = new FontIcon { Glyph = glyph };
        }

        if (key is not null)
        {
            item.KeyboardAcceleratorTextOverride = key;
        }

        item.Click += (_, _) => run();
        return item;
    }

    private static void ShowMenu(MenuFlyout menu, FrameworkElement anchor, ContextRequestedEventArgs args)
    {
        args.Handled = true;
        if (args.TryGetPosition(anchor, out var point))
        {
            menu.ShowAt(anchor, point);
        }
        else
        {
            menu.ShowAt(anchor);
        }
    }

    private static void ShowInFolder(string path) => Process.Start(new ProcessStartInfo
    {
        FileName = "explorer.exe",
        Arguments = $"/select,\"{path}\"",
        UseShellExecute = true
    });

    private static TItem? FindItem<TItem>(object source)
        where TItem : DependencyObject
    {
        for (var element = source as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is TItem item)
            {
                return item;
            }
        }

        return null;
    }

    // Thumbnails

    private async void Icon_Loaded(object sender, RoutedEventArgs e) => await LoadIconAsync((Image)sender);

    private async void IndexPicture_Changed(FrameworkElement sender, DataContextChangedEventArgs args) =>
        await LoadIndexPictureAsync((Image)sender, replace: true);

    private async void IndexPicture_Loaded(object sender, RoutedEventArgs e) =>
        await LoadIndexPictureAsync((Image)sender, replace: false);

    private async Task LoadIndexPictureAsync(Image image, bool replace)
    {
        await LoadIconAsync(image, replace);
        if (image.Parent is Grid row && row.FindName("IndexGlyph") is FontIcon glyph)
        {
            glyph.Visibility = Show(image.Source is null);
        }
    }

    private async void Icon_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        var image = (Image)sender;
        image.Source = null;
        await LoadIconAsync(image);
    }

    private async Task LoadIconAsync(Image image, bool replace = false)
    {
        // The grid recycles each image for different tiles as the user scrolls.
        var context = image.DataContext;
        var path = context switch
        {
            IconTile tile => tile.Icon is { IsDamaged: true } ? null : tile.Path,
            string firstIcon => firstIcon,
            ChangeRow change => change.Icon,
            _ => null
        };
        if (context is IconTile && FindItem<GridViewItem>(image) is not null)
        {
            image.Width = image.Height = PanelIconSize;
        }

        if (string.IsNullOrEmpty(path))
        {
            image.Source = context is IconTile { IsOriginal: true } ? _originalPicture : null;
            return;
        }

        var pixels = PixelsFor(image);
        if (!replace && image.Source is BitmapImage shown && shown.DecodePixelWidth == pixels)
        {
            return;
        }

        var picture = await _thumbnails.GetAsync(path, pixels);
        // The cell may already belong to another icon.
        if (ReferenceEquals(image.DataContext, context) && PixelsFor(image) == pixels)
        {
            image.Source = picture;
        }
    }

    private static int PixelsFor(FrameworkElement element)
    {
        var width = double.IsNaN(element.Width) ? element.ActualWidth : element.Width;
        return Math.Clamp((int)Math.Ceiling(width * (element.XamlRoot?.RasterizationScale ?? 1)), 1, 256);
    }

    private static TChild? FindChild<TChild>(DependencyObject parent)
        where TChild : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            var found = child as TChild ?? FindChild<TChild>(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }
}
