using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using IconReplacer.Core;

namespace IconReplacer.AppModel;

public sealed record ShelfIcon(string Name, string Collection, string FullPath, bool IsDamaged = false, bool IsStarter = false);

public sealed record IconShelfSnapshot(
    IReadOnlyList<ShelfIcon> Icons,
    IReadOnlyList<string> Collections,
    IReadOnlyList<ShelfIcon> Recents,
    IReadOnlyList<IReadOnlyList<ShelfIcon>> Duplicates,
    IReadOnlyList<ShelfIcon> Damaged,
    IReadOnlyDictionary<string, IReadOnlyList<TargetItem>> UsedBy,
    IReadOnlyDictionary<string, IReadOnlyList<TargetItem>> RestorableBy,
    IReadOnlyDictionary<string, string> ImportedSources,
    IReadOnlyList<RestoreRecord> Changes)
{
    public static IconShelfSnapshot Empty { get; } =
        new([], [], [], [], [], new Dictionary<string, IReadOnlyList<TargetItem>>(),
            new Dictionary<string, IReadOnlyList<TargetItem>>(), new Dictionary<string, string>(), []);
}

/// <summary>Reads the library as the person sees it: readable names, no duplicate copies, last used first.</summary>
public sealed partial class IconShelfService
{
    public const int RecentLimit = 12;

    // Reading every icon again on each refresh would be slow. A changed file has another size or time.
    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written), string> Hashes = new();

    public OperationResult<IconShelfSnapshot> Load(IconLibraryPaths paths)
    {
        var catalog = new IconCatalogService().Scan(paths);
        if (catalog.Value is null)
        {
            return OperationResult<IconShelfSnapshot>.Failure(catalog.Error);
        }

        var changes = new RestoreRecordStore(paths.RestoreStateFile).List();
        if (changes.Value is null)
        {
            return OperationResult<IconShelfSnapshot>.Failure(changes.Error);
        }

        var copies = FindImportedCopies(catalog.Value.Entries);
        var icons = catalog.Value.Entries
            .Where(entry => !copies.ContainsKey(entry.FullPath))
            .Select(entry => new ShelfIcon(
                ReadableName(entry.DisplayName, IsImported(entry)),
                entry.Category?.Name ?? string.Empty,
                entry.FullPath, IsStarter: MatchesStarter(entry)))
            .OrderBy(icon => icon.Collection, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(icon => icon.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        var byPath = icons.ToDictionary(icon => icon.FullPath, StringComparer.OrdinalIgnoreCase);

        // Every applied icon is a copy in Imported. Show the library icon it came from when it still exists.
        var recents = changes.Value
            .OrderByDescending(change => change.CreatedAt)
            .Select(change => copies.GetValueOrDefault(change.AppliedIconPath, change.AppliedIconPath))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => byPath.GetValueOrDefault(path))
            .OfType<ShelfIcon>()
            .Take(RecentLimit)
            .ToArray();

        var protectedFiles = FilesInUse(changes.Value);
        // Older choices remain protected, but only the latest one describes the icon in Explorer.
        var usedBy = changes.Value
            .Where(change => change.Status != RestoreRecordStatus.Restored)
            .OrderByDescending(change => change.CreatedAt)
            .DistinctBy(change => change.Target.FullPath, StringComparer.OrdinalIgnoreCase)
            .Select(change => (Path: copies.GetValueOrDefault(change.AppliedIconPath, change.AppliedIconPath), change.Target))
            .GroupBy(use => use.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                IReadOnlyList<TargetItem> (group) => group.Select(use => use.Target).Distinct().ToArray(),
                StringComparer.OrdinalIgnoreCase);

        // Map protected copies to their visible cells, without counting the current choice twice.
        var restorableBy = protectedFiles
            .GroupBy(pair => copies.GetValueOrDefault(pair.Key, pair.Key), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                IReadOnlyList<TargetItem> (group) => group.SelectMany(pair => pair.Value)
                    .ExceptBy(usedBy.GetValueOrDefault(group.Key, []).Select(target => target.FullPath),
                        target => target.FullPath, StringComparer.OrdinalIgnoreCase).ToArray(),
                StringComparer.OrdinalIgnoreCase);

        return OperationResult<IconShelfSnapshot>.Success(new IconShelfSnapshot(
            icons,
            catalog.Value.Categories.Select(category => category.Name).ToArray(),
            recents,
            FindDuplicates(icons.Where(icon => !protectedFiles.ContainsKey(icon.FullPath))),
            catalog.Value.Warnings.Select(warning => new ShelfIcon(
                Path.GetFileName(warning.Path), CollectionOf(warning.Path, paths), warning.Path, IsDamaged: true)).ToArray(),
            usedBy,
            restorableBy,
            copies,
            changes.Value.OrderByDescending(change => change.CreatedAt).ToArray()));
    }

    /// <summary>
    /// The files that folders and shortcuts point at now, or would point at again after a restore.
    /// A target that is no longer at its path still counts: a renamed folder keeps using its icon.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<TargetItem>> FilesInUse(IEnumerable<RestoreRecord> changes) =>
        changes
            .Where(change => change.Status != RestoreRecordStatus.Restored)
            .SelectMany(change => new[] { change.AppliedIconPath, IconLocation.Before(change)?.Path }
                .OfType<string>()
                .Select(path => (Path: path, change.Target)))
            .GroupBy(use => use.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                IReadOnlyList<TargetItem> (group) => group.Select(use => use.Target).Distinct().ToArray(),
                StringComparer.OrdinalIgnoreCase);

    public static string ReadableName(string fileName, bool imported)
    {
        var name = imported ? WithoutImportSuffix(fileName) : fileName;
        var words = name.Split(['_', '-', ' '], StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0
            ? fileName
            : string.Join(' ', words.Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }

    internal static string WithoutImportSuffix(string fileName) => ImportSuffix().Replace(fileName, string.Empty);

    internal static string? Hash(string path)
    {
        try
        {
            var file = new FileInfo(path);
            var key = (path, file.Length, file.LastWriteTimeUtc);
            if (!Hashes.TryGetValue(key, out var hash))
            {
                using var input = File.OpenRead(path);
                hash = Convert.ToHexString(SHA256.HashData(input));
                Hashes[key] = hash;
            }

            return hash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static ShelfIcon[][] FindDuplicates(IEnumerable<ShelfIcon> icons) =>
        icons
            .GroupBy(icon => new FileInfo(icon.FullPath) is { Exists: true } file ? file.Length : 0)
            .Where(sameSize => sameSize.Key > 0 && sameSize.Skip(1).Any())
            .SelectMany(sameSize => sameSize
                .GroupBy(icon => Hash(icon.FullPath))
                .Where(same => same.Key is not null && same.Skip(1).Any())
                .Select(same => same.ToArray()))
            .ToArray();

    private static string CollectionOf(string file, IconLibraryPaths paths)
    {
        var folder = Path.GetDirectoryName(file) ?? string.Empty;
        return string.Equals(folder, paths.LibraryRoot, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : Path.GetFileName(folder);
    }

    private static Dictionary<string, string> FindImportedCopies(IReadOnlyList<IconLibraryEntry> entries)
    {
        var copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var bySize = entries.Where(entry => !IsImported(entry)).ToLookup(entry => entry.LengthBytes);
        foreach (var imported in entries.Where(IsImported))
        {
            // Read file contents only when another icon has the same size.
            var sameSize = bySize[imported.LengthBytes].ToArray();
            if (sameSize.Length == 0 || Hash(imported.FullPath) is not { } hash)
            {
                continue;
            }

            if (sameSize.FirstOrDefault(entry => Hash(entry.FullPath) == hash) is { } source)
            {
                copies[imported.FullPath] = source.FullPath;
            }
        }

        return copies;
    }

    private static readonly Lazy<Dictionary<string, FileInfo>> Starters = new(() =>
        StarterCollectionService.CollectionNames
            .Select(name => new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "Assets", "Starter", name)))
            .Where(directory => directory.Exists)
            .SelectMany(directory => directory.EnumerateFiles("*.ico"))
            .ToDictionary(file => Path.GetFileNameWithoutExtension(file.Name), StringComparer.OrdinalIgnoreCase));

    // A collection can change. A matching name alone must never translate someone's custom artwork.
    private static bool MatchesStarter(IconLibraryEntry entry)
    {
        var stem = IsImported(entry) ? WithoutImportSuffix(entry.DisplayName) : entry.DisplayName;
        return Starters.Value.TryGetValue(stem, out var starter) && starter.Length == entry.LengthBytes &&
            Hash(starter.FullName) is { } hash && Hash(entry.FullPath) == hash;
    }

    private static bool IsImported(IconLibraryEntry entry) =>
        string.Equals(entry.Category?.Name, IconLibraryPaths.ImportedFolderName, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"-[0-9a-f]{8}(-\d+)?$")]
    private static partial Regex ImportSuffix();
}
