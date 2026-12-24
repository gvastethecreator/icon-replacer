namespace IconReplacer.Core;

public sealed class IconCatalogService
{
    public OperationResult<IconCatalog> Scan(
        IconLibraryPaths paths,
        IconValidationOptions? validationOptions = null)
    {
        try
        {
            Directory.CreateDirectory(paths.LibraryRoot);
            Directory.CreateDirectory(paths.ImportedRoot);
        }
        catch (UnauthorizedAccessException ex)
        {
            return OperationResult<IconCatalog>.Failure(new IconReplacerError(
                ErrorCode.PermissionDenied,
                "The icon library could not be created.",
                ex.Message));
        }
        catch (IOException ex)
        {
            return OperationResult<IconCatalog>.Failure(new IconReplacerError(
                ErrorCode.Unknown,
                "The icon library could not be created.",
                ex.Message));
        }

        var entries = new List<IconLibraryEntry>();
        var categories = new List<IconCategory>();
        var warnings = new List<IconCatalogWarning>();

        AddFiles(paths.LibraryRoot, category: null);

        foreach (var directory in List(paths.LibraryRoot, () => Directory.EnumerateDirectories(paths.LibraryRoot)))
        {
            if (!ShouldInclude(directory))
            {
                continue;
            }

            var category = new IconCategory(Path.GetFileName(directory), Path.GetFullPath(directory));
            categories.Add(category);
            AddFiles(directory, category);
        }

        return OperationResult<IconCatalog>.Success(new IconCatalog(
            paths.LibraryRoot,
            entries.OrderBy(entry => entry.Category?.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            categories.OrderBy(category => category.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            warnings.ToArray()));

        void AddFiles(string directory, IconCategory? category)
        {
            foreach (var file in List(directory, () => Directory.EnumerateFiles(directory, "*.ico")))
            {
                if (!ShouldInclude(file))
                {
                    continue;
                }

                var validation = IconValidator.Validate(file, validationOptions);
                if (!validation.Succeeded || validation.Value is null)
                {
                    warnings.Add(new IconCatalogWarning(file, validation.Error));
                    continue;
                }

                entries.Add(new IconLibraryEntry(
                    Path.GetFileNameWithoutExtension(file),
                    validation.Value.FullPath,
                    category,
                    validation.Value.LengthBytes));
            }
        }

        // One locked or protected item must not hide the rest of the library.
        string[] List(string directory, Func<IEnumerable<string>> enumerate)
        {
            try
            {
                return enumerate().Order(StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AddAccessWarning(directory, ex);
                return [];
            }
        }

        bool ShouldInclude(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != FileAttributes.ReparsePoint;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AddAccessWarning(path, ex);
                return false;
            }
        }

        void AddAccessWarning(string path, Exception exception)
        {
            warnings.Add(new IconCatalogWarning(path, new IconReplacerError(
                exception is UnauthorizedAccessException ? ErrorCode.PermissionDenied : ErrorCode.Unknown,
                "A library item could not be read.",
                exception.Message)));
        }
    }
}
