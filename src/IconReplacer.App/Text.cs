using CommunityToolkit.Mvvm.ComponentModel;
using IconReplacer.AppModel;
using IconReplacer.Core;

namespace IconReplacer.App;

/// <summary>Every visible or spoken string, in English and Spanish.</summary>
public sealed partial class Text : ObservableObject
{
    private static readonly Dictionary<string, string> StarterNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Red"] = "Rojo", ["Orange"] = "Naranja", ["Amber"] = "Ámbar", ["Lime"] = "Lima", ["Purple"] = "Morado",
        ["Magenta"] = "Magenta", ["Pink"] = "Rosa", ["Brown"] = "Marrón", ["Sand"] = "Arena", ["Silver"] = "Plata",
        ["Graphite"] = "Grafito", ["Black"] = "Negro",
        ["Star"] = "Estrella", ["Heart"] = "Corazón", ["Document"] = "Documento", ["Image"] = "Imagen",
        ["Music"] = "Música", ["Download"] = "Descargas", ["Code"] = "Código", ["Lock"] = "Candado", ["Home"] = "Casa",
        ["Video"] = "Vídeo", ["Game"] = "Juegos", ["Book"] = "Libro", ["Briefcase"] = "Maletín", ["Camera"] = "Cámara",
        ["People"] = "Personas", ["Money"] = "Dinero", ["Check"] = "Hecho", ["Clock"] = "Reloj", ["Cloud"] = "Nube",
        ["Archive"] = "Archivo"
    };

    public static Text Current { get; } = new();

    [ObservableProperty]
    public partial bool Spanish { get; set; }

    partial void OnSpanishChanged(bool value) => OnPropertyChanged(string.Empty);

    private string T(string english, string spanish) => Spanish ? spanish : english;

    public string Original => T("Original icon", "Icono original");
    public string Undo => T("Undo", "Deshacer");
    public string UndoTip => T("Undo (Ctrl+Z)", "Deshacer (Ctrl+Z)");
    public string Changes => T("Changes", "Cambios");
    public string Enlarge => T("Enlarge", "Ampliar");
    public string Close => T("Close", "Cerrar");
    public string CloseTip => T("Close (Esc)", "Cerrar (Esc)");
    public string Settings => T("Settings", "Ajustes");
    public string AddIcons => T("Add icons", "Añadir iconos");
    public string AddFolder => T("Add a folder", "Añadir una carpeta");
    public string NewCollection => T("New collection", "Nueva colección");
    public string CollectionActions => T("Collection", "Colección");
    public string Rename => T("Rename", "Renombrar");
    public string RenameTip => T("Rename (F2)", "Renombrar (F2)");
    public string Delete => T("Delete", "Eliminar");
    public string DeleteKey => T("Del", "Supr");
    public string ChangeIcon => T("Change icon", "Cambiar icono");
    public string DeleteTip => T("Delete (Del)", "Eliminar (Supr)");
    public string MoveTo => T("Move to", "Mover a");
    public string CopyTo => T("Copy to", "Copiar a");
    public string UseIcon => T("Use on folders", "Usar en carpetas");
    public string UseIconTip => T("Use on folders (Enter)", "Usar en carpetas (Intro)");
    public string ShowInFolder => T("Show in folder", "Mostrar en la carpeta");
    public string ClearIcons => T("Clear selection (Esc)", "Quitar selección (Esc)");
    public string NameLabel => T("Name", "Nombre");
    public string Duplicates => T("Duplicates", "Repetidos");
    public string Damaged => T("Damaged", "Dañados");
    public string EmptyCollection => T("Drop icons here", "Suelta iconos aquí");
    public string Undone => T("Undone", "Deshecho");
    public string AddStarters => T("Starter icons", "Iconos de inicio");
    public string AddStartersTip => T(
        "Adds the Colors and Symbols collections. Delete them whenever you like.",
        "Añade las colecciones Colores y Símbolos. Puedes borrarlas cuando quieras.");
    public string StartersPresent => T("They are already in your library", "Ya están en tu biblioteca");
    public string Add => T("Add", "Añadir");
    public string Collections => T("Collections", "Colecciones");
    public string CollectionsWidth => T("Width of the collections list", "Ancho de la lista de colecciones");
    public string All => T("All", "Todos");
    public string Loose => T("No collection", "Sin colección");
    public string IconSize => T("Icon size", "Tamaño de los iconos");
    public string Icons => T("Icons", "Iconos");
    public string ChooseFolder => T("Choose folders", "Elegir carpetas");
    public string ClearTargets => T("Clear selection", "Quitar selección");
    public string Theme => T("Theme", "Tema");
    public string ThemeSystem => T("Windows", "Windows");
    public string ThemeLight => T("Light", "Claro");
    public string ThemeDark => T("Dark", "Oscuro");
    public string Language => T("Language", "Idioma");
    public string Library => T("Library", "Biblioteca");
    public string OpenFolder => T("Open folder", "Abrir carpeta");
    public string Updates => T("Updates", "Actualizaciones");
    public string CheckUpdates => T("Check", "Buscar");
    public string CheckUpdatesTip => DistributionChannelPolicy.UpdatesManagedByStore
        ? T("Managed by Microsoft Store", "A cargo de Microsoft Store")
        : T("Asks GitHub for the latest release", "Pregunta a GitHub por la última versión");
    public string Checking => T("Checking…", "Buscando…");
    public string Download => T("Download", "Descargar");
    public string About => T("About", "Acerca de");
    public string SourceCode => T("Source code", "Código fuente");
    public string Licence => T("GPL-3.0 license", "Licencia GPL-3.0");
    public string EmptyLibrary => T("Drop your .ico files here", "Suelta aquí tus archivos .ico");
    public string NoMatches => T("Nothing with that name", "Nada con ese nombre");
    public string NoChanges => T("No changes yet", "Aún no hay cambios");
    public string Restored => T("Restored", "Restaurado");
    public string MissingTarget => T("It is no longer there", "Ya no está ahí");
    public string NothingChanged => T("Nothing was changed", "No se cambió nada");
    public string Reading => T("Reading icons", "Leyendo iconos");

    public string SearchHint(int icons) => icons == 1
        ? T("Search 1 icon", "Buscar en 1 icono")
        : T($"Search {icons:N0} icons", $"Buscar entre {icons:N0} iconos");

    public string Targets(int count) => T($"{count:N0} items", $"{count:N0} elementos");

    public string IconCount(int count) => count == 1 ? T("1 icon", "1 icono") : T($"{count:N0} icons", $"{count:N0} iconos");

    public string UsedBy(IReadOnlyList<string> names) => names.Count switch
    {
        0 => string.Empty,
        1 => T($"Used by {names[0]}", $"Lo usa {names[0]}"),
        _ => T($"Used by {names[0]} and {names.Count - 1:N0} more", $"Lo usan {names[0]} y {names.Count - 1:N0} más")
    };

    public string Deleted(string what, int count = 1) => T($"{what} deleted",
        count == 1 ? $"{what}: eliminado" : $"{what}: eliminados");

    public string CanRestoreIcon(string[] users) => users.Length == 1
        ? T($"{users[0]} can go back to this icon", $"{users[0]} puede volver a este icono")
        : T($"{string.Join(" and ", users)} can go back to this icon", $"{string.Join(" y ", users)} pueden volver a este icono");

    public string Moved(string what, string collection) => T($"{what} → {collection}", $"{what} → {collection}");

    public string Keeps(string[] users) => users.Length == 1
        ? T($"{users[0]} keeps its icon", $"{users[0]} conserva su icono")
        : T($"{string.Join(" and ", users)} keep their icon", $"{string.Join(" y ", users)} conservan su icono");

    public string KeepIn(string collection) => T($"Keep in {collection}", $"Dejar en {collection}");

    public string KeepOne => T("Keep one of each", "Dejar uno de cada");

    public string Shrink => T("Shrink", "Reducir");


    public string Added(int added, int known, int failed)
    {
        var parts = new List<string>();
        if (added > 0)
        {
            parts.Add(added == 1 ? T("1 icon added", "1 icono añadido") : T($"{added:N0} icons added", $"{added:N0} iconos añadidos"));
        }

        if (known > 0)
        {
            parts.Add(T($"{known:N0} already there", $"{known:N0} ya estaban"));
        }

        if (failed > 0)
        {
            parts.Add(T($"{failed:N0} could not be read", $"{failed:N0} no se pudieron leer"));
        }

        return string.Join(" · ", parts);
    }

    public string Partly(int changed, int total) => T($"{changed} of {total} changed", $"{changed} de {total} cambiados");

    public string RestoreTarget(string name) => T($"Restore {name}", $"Restaurar {name}");

    public string Version(string number) => T($"Version {number}", $"Versión {number}");

    public string UpdateResult(AppUpdateSnapshot update) => update.Status switch
    {
        AppUpdateStatus.UpdateAvailable => Version(GitHubReleaseUpdateService.FormatVersion(update.LatestVersion!)),
        AppUpdateStatus.UpToDate when DistributionChannelPolicy.UpdatesManagedByStore =>
            T("Microsoft Store keeps it up to date", "Microsoft Store la mantiene al día"),
        AppUpdateStatus.UpToDate => T("Up to date", "Al día"),
        AppUpdateStatus.NoPublishedRelease => T("No release published yet", "Aún no hay ninguna publicada"),
        _ => T("GitHub did not answer", "GitHub no respondió")
    };

    public string Problem(ErrorCode code) => code switch
    {
        ErrorCode.PathNotFound => MissingTarget,
        ErrorCode.UnsupportedTarget => T("Only local folders and shortcuts", "Solo carpetas locales y accesos directos"),
        ErrorCode.RemotePathUnsupported => T("Network folders are not supported", "No admite carpetas de red"),
        ErrorCode.InvalidIcon => T("That icon cannot be read", "Ese icono no se puede leer"),
        ErrorCode.PermissionDenied => T("Windows did not allow the change", "Windows no permitió el cambio"),
        ErrorCode.AlreadyExists => T("That name is already taken", "Ese nombre ya existe"),
        ErrorCode.InvalidArgument => T("That name cannot be used", "Ese nombre no sirve"),
        ErrorCode.InUse => T("A folder is using it", "Una carpeta lo está usando"),
        ErrorCode.PartialFailure => T("The change was left halfway", "El cambio quedó a medias"),
        _ => T("It could not be done", "No se pudo hacer")
    };

    public string CollectionName(string collection) => collection switch
    {
        "" => Loose,
        IconLibraryPaths.ImportedFolderName => T("Added", "Añadidos"),
        "Colors" => T("Colors", "Colores"),
        "Symbols" => T("Symbols", "Símbolos"),
        _ => IconShelfService.ReadableName(collection, imported: false)
    };

    public string IconName(ShelfIcon icon) => Spanish ? SpanishName(icon) : icon.Name;

    public static string SpanishName(ShelfIcon icon) =>
        StarterCollectionService.CollectionNames.Contains(icon.Collection) &&
        !icon.IsDamaged && StarterNames.TryGetValue(icon.Name, out var name)
            ? name
            : icon.Name;

    public string When(DateTimeOffset moment)
    {
        var elapsed = DateTimeOffset.Now - moment;
        return elapsed.TotalMinutes < 1 ? T("now", "ahora")
            : elapsed.TotalHours < 1 ? T($"{(int)elapsed.TotalMinutes} min ago", $"hace {(int)elapsed.TotalMinutes} min")
            : elapsed.TotalDays < 1 ? T($"{(int)elapsed.TotalHours} h ago", $"hace {(int)elapsed.TotalHours} h")
            : moment.LocalDateTime.ToString("d MMM yyyy", new System.Globalization.CultureInfo(Spanish ? "es" : "en"));
    }
}
