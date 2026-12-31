using IconReplacer.Core;

namespace IconReplacer.AppModel;

/// <summary>The file and index an item takes its icon from. Null means Windows chooses the icon.</summary>
public sealed record IconLocation(string Path, int Index)
{
    private static readonly string[] IconKeys = ["IconResource", "IconFile", "IconIndex"];

    public static IconLocation? Current(TargetItem target)
    {
        try
        {
            if (target.Kind == TargetKind.Shortcut)
            {
                return new ShellLinkClient().Read(target.FullPath).Value is { } link
                    ? Create(link.IconPath, link.IconIndex)
                    : null;
            }

            var settings = System.IO.Path.Combine(target.FullPath, "desktop.ini");
            return File.Exists(settings)
                ? FromValues(DesktopIniDocument.Load(settings)
                    .CaptureValues(DesktopIniDocument.ShellClassInfoSection, IconKeys), target.FullPath)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static IconLocation? Before(RestoreRecord change) => change.PreviousState switch
    {
        FolderRestoreSnapshot folder => FromValues(folder.PreviousShellClassInfoValues, change.Target.FullPath),
        ShortcutRestoreSnapshot shortcut => Create(shortcut.PreviousIconPath, shortcut.PreviousIconIndex),
        _ => null
    };

    private static IconLocation? FromValues(IReadOnlyDictionary<string, string?> values, string folder)
    {
        IconLocation? Resolve(string? name, int index)
        {
            var location = Create(name, index);
            if (location is null || FileSystemPathPolicy.IsRemoteOrUnsupported(location.Path))
            {
                return location;
            }

            try
            {
                return location with { Path = System.IO.Path.GetFullPath(location.Path, folder) };
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return null;
            }
        }

        if (values.GetValueOrDefault("IconResource") is { Length: > 0 } resource)
        {
            var comma = resource.LastIndexOf(',');
            return comma > 0 && int.TryParse(resource.AsSpan(comma + 1), out var index)
                ? Resolve(resource[..comma], index)
                : Resolve(resource, 0);
        }

        _ = int.TryParse(values.GetValueOrDefault("IconIndex"), out var fileIndex);
        return Resolve(values.GetValueOrDefault("IconFile"), fileIndex);
    }

    private static IconLocation? Create(string? path, int index) => string.IsNullOrWhiteSpace(path)
        ? null
        : new IconLocation(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')), index);
}
