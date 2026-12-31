// From the repository root in PowerShell:
// ./.agents/skills/winui-ui-testing/scripts/Capture-WinUI.ps1 -Project src/IconReplacer.App/IconReplacer.App.csproj -Fixture scripts/ui-capture/IconReplacer.targets -Scenario panel -Width 376 -Height 520 -Theme dark -Output .scratch/ui-capture/panel.png
using IconReplacer.App;
using IconReplacer.App.Views;
using IconReplacer.AppModel;
using IconReplacer.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace WinUIProof
{
    internal sealed partial class CaptureApp : App
    {
        private IconPage CreateView()
        {
            // The library, the history and the folders are made here for this run. The real ones stay unopened.
            Paths = IconLibraryPaths.FromRoots(
                Path.Combine(DataDirectory, "home"), Path.Combine(DataDirectory, "appdata")).Value!;
            var spanish = Scenario.StartsWith("es-", StringComparison.Ordinal);
            var scenario = spanish ? Scenario[3..] : Scenario;
            Preferences = new Preferences
            {
                Theme = Setting("THEME"),
                Language = spanish ? "es" : "en",
                StarterIconsOffered = true
            };
            Text.Current.Spanish = spanish;
            var page = new IconPage();
            PrepareAsync = () => page.PreparePreviewAsync(scenario, DataDirectory);
            BeginMotion = scenario switch
            {
                "library-tour" => () => _ = page.TourAsync(),
                "panel" => () => page.Model.Search = "st",
                _ => null
            };
            return page;
        }
    }
}

namespace IconReplacer.App.Views
{
    public sealed partial class IconPage
    {
        internal async Task PreparePreviewAsync(string scenario, string root)
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, T.Spanish ? "Proyectos" : "Projects",
                T.Spanish ? "Proyecto Norte" : "North Project")).FullName;
            var other = Directory.CreateDirectory(Path.Combine(root, T.Spanish ? "Facturas" : "Invoices")).FullName;
            var library = App.Paths.LibraryRoot;
            if (scenario != "library-empty")
            {
                new StarterCollectionService().Add(Path.Combine(AppContext.BaseDirectory, "Assets", "Starter"), App.Paths);
                Directory.CreateDirectory(Path.Combine(library, "Clients"));
                Directory.CreateDirectory(Path.Combine(library, "Work"));
                File.Copy(Path.Combine(library, "Symbols", "Briefcase.ico"), Path.Combine(library, "Work", "Office.ico"));
                File.WriteAllText(Path.Combine(library, "Work", "broken.ico"), "not an icon");
                if (scenario != "changes-empty")
                {
                    Apply(other, "Money");
                    Apply(folder, "Star");
                }
            }

            var panel = scenario.StartsWith("panel", StringComparison.Ordinal) || scenario == "bar";
            Start(
                ChangeIconRequest.FromSelection(panel || scenario == "library-target"
                    ? [new ShellSelectionItem(folder, IsDirectory: true)]
                    : []),
                panel ? WindowShape.Panel : WindowShape.Library);
            // Item transitions wait for a visible window.
            foreach (var list in new ListViewBase[] { IconGrid, Chips, CollectionsList, ChangesList })
            {
                list.ItemContainerTransitions = [];
            }

            await LoadAsync();
            UpdateLayout();
            var section = scenario switch
            {
                "library-duplicates" => CollectionItem.Duplicates,
                "library-damaged" => CollectionItem.Damaged,
                "collection-empty" => "Clients",
                "library-selected" => "Symbols",
                "library-in-use" => "Symbols",
                _ => null
            };
            if (section is not null)
            {
                JumpTo(section);
            }
            switch (scenario)
            {
                case "no-results" or "panel-no-results":
                    Model.Search = T.Spanish ? "ballena" : "whale";
                    break;
                case "panel-search":
                    Model.Search = "ca";
                    break;
                case "library-selected":
                    UpdateLayout();
                    foreach (var tile in Model.Tiles.Where(tile => tile.Icon?.Collection == "Symbols").Take(3))
                    {
                        Choose(tile, true, false);
                    }

                    break;
                case "library-in-use":
                    UpdateLayout();
                    Choose(Model.Tiles.First(tile => tile.Icon?.Name == "Star"), false, false);
                    break;
                case "changes" or "changes-empty":
                    ShowView(ChangesView);
                    break;
                case "settings":
                    ShowView(SettingsView);
                    break;
                case "bar":
                    await PickAsync(Model.Tiles.First(tile => tile.Icon?.Name == "Heart"));
                    ShowBar();
                    break;
            }

            UpdateLayout();
            await LoadImagesAsync(this);
            await Task.Delay(500);
            UpdateLayout();

            void Apply(string target, string icon)
            {
                var applied = new IconApplyService().Apply(
                    target, Path.Combine(library, "Symbols", icon + ".ico"), App.Paths);
                if (!applied.Succeeded)
                {
                    throw new InvalidOperationException(applied.Error.Message);
                }
            }
        }

        /// <summary>Tidying a library: select, move, undo, delete, undo, then the duplicates. Record about 13 seconds.</summary>
        internal async Task TourAsync()
        {
            Open("Symbols");
            await Task.Delay(1100);
            foreach (var tile in Model.Tiles.Where(tile => tile.Icon?.Collection == "Symbols").Skip(3).Take(4).ToArray())
            {
                Choose(tile, true, false);
                await Task.Delay(220);
            }

            await Task.Delay(700);
            await TransferAsync(Model.Selection, "Clients", copy: false);
            await Task.Delay(1300);
            Open("Clients");
            await Task.Delay(1300);
            await UndoAsync();
            Open("Symbols");
            await Task.Delay(1100);
            foreach (var tile in Model.Tiles.Where(tile => tile.Icon?.Collection == "Symbols").Skip(1).Take(3).ToArray())
            {
                Choose(tile, true, false);
            }

            await Task.Delay(900);
            await Model.DeleteAsync(Model.Selection);
            await Task.Delay(1300);
            await UndoAsync();
            await Task.Delay(1100);
            Open(CollectionItem.Duplicates);

            void Open(string key) => JumpTo(key);
        }

        private async Task LoadImagesAsync(DependencyObject root)
        {
            if (root is Image { DataContext: IconTile or CollectionItem or ChangeRow } image)
            {
                await LoadIconAsync(image);
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                await LoadImagesAsync(VisualTreeHelper.GetChild(root, i));
            }
        }
    }
}
