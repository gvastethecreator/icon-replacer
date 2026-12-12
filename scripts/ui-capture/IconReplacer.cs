// From the repository root in PowerShell:
// ./.agents/skills/winui-ui-testing/scripts/Capture-WinUI.ps1 -Project src/IconReplacer.App/IconReplacer.App.csproj -Fixture scripts/ui-capture/IconReplacer.targets -Scenario settings -Width 1120 -Height 680 -Theme dark -Output .scratch/ui-capture/settings.png
using IconReplacer.App;
using IconReplacer.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace WinUIProof
{
    internal sealed partial class CaptureApp : App
    {
        private MainPage CreateView()
        {
            if (Scenario is not ("default" or "settings"))
                throw new ArgumentException("Use settings.");

            var page = new MainPage();
            page.PrepareSettingsPreview();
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
        internal void PrepareSettingsPreview()
        {
            // Detach before joining the visual tree so the real library and history stay unopened.
            Loaded -= MainPage_Loaded;
            var theme = (ResourceDictionary)Resources.ThemeDictionaries[RequestedTheme.ToString()];
            Background = (Brush)theme["GalleryContentSurfaceBrush"];
            ViewModel.LibraryPath = @"C:\Demo\Icon Library";
            ViewModel.IsBusy = false;
            ViewModel.SelectSection(MainPageViewModel.SettingsSection);
            AppNavigation.SelectedItem = SettingsNavItem;
            SyncThemeSelector();
            Bindings.Update();
        }
    }
}
