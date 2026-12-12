// From the repository root in PowerShell:
// ./.agents/skills/winui-ui-testing/scripts/Capture-WinUI.ps1 -Project src/IconReplacer.App/IconReplacer.App.csproj -Fixture scripts/ui-capture/IconReplacer.targets -Scenario settings -Width 1120 -Height 680 -Theme dark -Output .scratch/ui-capture/settings.png
using IconReplacer.App;
using IconReplacer.App.ViewModels;
using IconReplacer.AppModel;
using IconReplacer.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace WinUIProof
{
    internal sealed partial class CaptureApp : App
    {
        private MainPage CreateView()
        {
            var page = new MainPage();
            page.PreparePreview(Scenario);
            if (Scenario == "library") BeginMotion = page.FilterPreview;
            PrepareAsync = page.SettlePreviewAsync;
            return page;
        }
    }
}

namespace IconReplacer.App
{
    // The view model reads preferences in its constructor, before the page loads.
    internal sealed class ThemePreferenceStore
    {
        public AppThemePreference Load() => Application.Current.RequestedTheme == ApplicationTheme.Light
            ? AppThemePreference.Light : AppThemePreference.Dark;

        public void Save(AppThemePreference preference) { }
    }

    public sealed partial class MainPage
    {
        internal void PreparePreview(string scenario)
        {
            // Detach before joining the visual tree so the real library and history stay unopened.
            Loaded -= MainPage_Loaded;
            var theme = (ResourceDictionary)Resources.ThemeDictionaries[RequestedTheme.ToString()];
            Background = (Brush)theme["GalleryContentSurfaceBrush"];
            var item = scenario switch
            {
                "default" or "settings" => SettingsNavItem,
                "library" or "library-empty" or "library-no-results" or "library-warning" => LibraryNavItem,
                "recent" or "recent-empty" => RecentNavItem,
                "about" or "about-update" => AboutNavItem,
                _ => throw new ArgumentException($"Unknown capture scenario: {scenario}")
            };
            ViewModel.PreparePreview(scenario);
            ViewModel.SelectSection((string)item.Tag);
            AppNavigation.SelectedItem = item;
            SearchBox.Text = ViewModel.SearchText;
            SyncThemeSelector();
            Bindings.Update();
        }

        internal void FilterPreview()
        {
            SearchBox.Text = "Launcher";
            ViewModel.SearchText = SearchBox.Text;
            Bindings.Update();
        }

        internal async Task SettlePreviewAsync()
        {
            if (ViewModel.IsRecentVisible && FindHistory(RecentSectionRoot) is { } history)
            {
                history.ItemContainerTransitions = [];
                history.ItemsPanel = (ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
                    """<ItemsPanelTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel/></ItemsPanelTemplate>""");
            }
            UpdateGalleryLayout();
            UpdateLayout();
            await LoadPreviewsAsync(this);
            UpdateLayout();
            if (ViewModel.IsRecentVisible && ViewModel.HasRecentChanges &&
                FindHistory(RecentSectionRoot)?.ContainerFromIndex(0) is not ListViewItem { ActualHeight: > 0 })
                throw new InvalidOperationException("The sample history is missing.");
        }

        private static ListView? FindHistory(DependencyObject parent)
        {
            if (parent is ListView list) return list;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                if (FindHistory(VisualTreeHelper.GetChild(parent, i)) is { } child) return child;
            return null;
        }

        private async Task LoadPreviewsAsync(DependencyObject root)
        {
            if (root is ListViewBase items) items.ItemContainerTransitions = [];
            if (root is Image { Tag: string path } image)
            {
                await LoadIconPreviewAsync(image);
                if (image.Source is null)
                    throw new InvalidOperationException($"Missing preview: {path}");
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                await LoadPreviewsAsync(VisualTreeHelper.GetChild(root, i));
        }
    }
}

namespace IconReplacer.App.ViewModels
{
    public partial class MainPageViewModel
    {
        internal void PreparePreview(string scenario)
        {
            // Set this before selecting About, which otherwise starts a GitHub request.
            HasCheckedForUpdates = true;
            LibraryPath = @"C:\Demo\Icon Library";
            IsBusy = false;
            if (scenario is "about" or "about-update")
            {
                IsUpdateLinkVisible = scenario == "about-update";
                UpdateStatusTitle = IsUpdateLinkVisible ? "Update available" : "You're up to date";
                UpdateStatusMessage = IsUpdateLinkVisible ? "Version 2.0.0 is available."
                    : $"You are up to date with version {GitHubReleaseUpdateService.FormatVersion(_currentVersion)}.";
                LatestReleaseUri = IsUpdateLinkVisible ? ReleasesUri : null;
                UpdateActionText = "View version 2.0.0";
                return;
            }
            if (scenario is "default" or "settings" or "recent-empty")
                return;

            // Only packaged artwork is decoded. The example targets are display strings.
            var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
            var category = new IconCategory("App marks", assets);
            IconLibraryEntry Entry(string name, string file)
            {
                var asset = new FileInfo(Path.Combine(assets, file));
                return new(name, asset.FullName, category, asset.Length);
            }
            IconLibraryEntry[] entries = scenario == "library-empty" ? [] :
            [
                Entry("Launcher", "AppIcon.ico"),
                Entry("App tile", "AppIcon.png"),
                Entry("Store", "StoreLogo.png")
            ];
            ApplyCatalog(new IconCatalog(LibraryPath, entries, entries.Length == 0 ? [] : [category], []));
            if (entries.Length == 0)
                return;

            var date = new DateTimeOffset(2026, 4, 8, 12, 30, 0, TimeSpan.Zero);
            ApplyHistory(new RestoreHistorySnapshot("", RestoreHistoryFilter.All, 2, 1, 1, 1, 0,
            [
                new(new Guid("00000000-0000-0000-0000-000000000001"), TargetKind.Folder,
                    RestoreRecordStatus.Applied, date, @"C:\Demo\Sketches", entries[1].FullPath, true, true, true),
                new(new Guid("00000000-0000-0000-0000-000000000002"), TargetKind.Shortcut,
                    RestoreRecordStatus.Restored, date.AddHours(-2), @"C:\Demo\Studio.lnk", entries[0].FullPath, true, true, false)
            ]));
            if (scenario == "library-no-results")
                SearchText = "Travel";
            if (scenario == "library-warning")
                OpenStatus("Some icons were skipped", "2 files could not be previewed.", InfoBarSeverity.Warning);
        }
    }
}
