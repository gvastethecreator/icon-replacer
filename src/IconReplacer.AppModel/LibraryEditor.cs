using IconReplacer.Core;

namespace IconReplacer.AppModel;

public sealed record LibraryFailure(string Path, IconReplacerError Error);

/// <param name="Changed">Icons or collections that changed.</param>
/// <param name="Known">Imported icons that were already in the collection.</param>
/// <param name="Kept">Icons that stay because a folder or shortcut uses that very file.</param>
/// <param name="Failed">What could not be done.</param>
/// <param name="Collection">The collection to show afterwards.</param>
/// <param name="Undo">Puts everything back. Null when nothing changed.</param>
public sealed record LibraryEdit(
    int Changed,
    int Known,
    IReadOnlyList<ShelfIcon> Kept,
    IReadOnlyList<LibraryFailure> Failed,
    string? Collection,
    Action? Undo);

/// <summary>
/// Changes files of the library. Applied icons are separate copies in Imported, and a copy in use never
/// moves, so no folder loses its icon. Deleted files go to the Recycle Bin and can also be undone.
/// </summary>
public sealed class LibraryEditor(IconLibraryPaths paths, Action<string>? recycle = null)
{
    private static readonly char[] InvalidCharacters = Path.GetInvalidFileNameChars();

    private readonly Action<string> _recycle = recycle ?? RecycleBin.Send;

    public OperationResult<LibraryEdit> CreateCollection(string name) => Run(edit =>
    {
        var folder = NewPath(paths.LibraryRoot, name, string.Empty);
        Directory.CreateDirectory(folder);
        edit.Changed = 1;
        edit.Collection = Path.GetFileName(folder);
        edit.OnUndo(() => RemoveIfEmpty(folder));
    });

    public OperationResult<LibraryEdit> RenameCollection(string collection, string name) => Run(edit =>
    {
        var folder = FolderOf(collection);
        RefuseImported(collection);
        if (DirectlyUsed().Keys.Any(file => IsInside(file, folder)))
        {
            throw new EditException(ErrorCode.InUse, folder);
        }

        var renamed = NewPath(paths.LibraryRoot, name, string.Empty, except: folder);
        MoveFolder(folder, renamed);
        edit.Changed = 1;
        edit.Collection = Path.GetFileName(renamed);
        edit.OnUndo(() => MoveFolder(renamed, folder));
    });

    public OperationResult<LibraryEdit> DeleteCollection(string collection) => Run(edit =>
    {
        var folder = FolderOf(collection);
        RefuseImported(collection);
        var icons = Directory.EnumerateFiles(folder, "*.ico")
            .Select(file => new ShelfIcon(Path.GetFileNameWithoutExtension(file), collection, file))
            .ToArray();
        var used = DirectlyUsed();
        if (icons.Any(icon => used.ContainsKey(icon.FullPath)))
        {
            Delete(edit, icons, used);
            return;
        }

        var copies = icons.SelectMany(icon => UnusedCopies(icon, used)).Distinct().ToArray();
        Recycle(edit, folder);
        edit.Changed = icons.Length;
        foreach (var copy in copies)
        {
            Recycle(edit, copy);
        }
    });

    public OperationResult<LibraryEdit> Delete(IReadOnlyList<ShelfIcon> icons) =>
        Run(edit => Delete(edit, icons, DirectlyUsed()));

    public OperationResult<LibraryEdit> RenameIcon(ShelfIcon icon, string name) => Run(edit =>
    {
        if (DirectlyUsed().ContainsKey(icon.FullPath))
        {
            throw new EditException(ErrorCode.InUse, icon.FullPath);
        }

        var renamed = NewPath(
            Path.GetDirectoryName(icon.FullPath)!, name, Path.GetExtension(icon.FullPath), except: icon.FullPath);
        File.Move(icon.FullPath, renamed);
        edit.Changed = 1;
        edit.OnUndo(() => File.Move(renamed, icon.FullPath));
    });

    public OperationResult<LibraryEdit> Move(IReadOnlyList<ShelfIcon> icons, string collection) =>
        Transfer(icons, collection, copy: false);

    public OperationResult<LibraryEdit> Copy(IReadOnlyList<ShelfIcon> icons, string collection) =>
        Transfer(icons, collection, copy: true);

    /// <summary>Adds icon files to a collection. A folder becomes, or joins, the collection with its name.</summary>
    /// <param name="sources">Icon files and folders with icons.</param>
    /// <param name="collection">Null puts loose files with the other added icons.</param>
    public OperationResult<LibraryEdit> Import(IReadOnlyList<string> sources, string? collection) => Run(edit =>
    {
        foreach (var source in sources)
        {
            if (!Directory.Exists(source))
            {
                ImportFile(edit, source, FolderOf(collection ?? IconLibraryPaths.ImportedFolderName));
                continue;
            }

            if (IsInside(source, paths.LibraryRoot) || IsInside(paths.LibraryRoot, source))
            {
                edit.Failed.Add(new LibraryFailure(source, new IconReplacerError(
                    ErrorCode.AlreadyExists, "The folder is already part of the library.", source)));
                continue;
            }

            var files = Directory.EnumerateFiles(source, "*.ico", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true
            }).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            if (files.Length == 0)
            {
                edit.Failed.Add(new LibraryFailure(source, new IconReplacerError(
                    ErrorCode.PathNotFound, "The folder has no icons.", source)));
                continue;
            }

            var folder = Path.Combine(paths.LibraryRoot, Path.GetFileName(Path.TrimEndingDirectorySeparator(source)));
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
                edit.OnUndo(() => RemoveIfEmpty(folder));
            }

            foreach (var file in files)
            {
                ImportFile(edit, file, folder);
            }
        }
    });

    private OperationResult<LibraryEdit> Transfer(IReadOnlyList<ShelfIcon> icons, string collection, bool copy) => Run(edit =>
    {
        var folder = FolderOf(collection);
        var used = DirectlyUsed();
        edit.Collection = collection;
        foreach (var icon in icons)
        {
            Attempt(edit, icon.FullPath, () =>
            {
                if (IsInside(icon.FullPath, folder))
                {
                    return;
                }

                var stem = IconShelfService.WithoutImportSuffix(Path.GetFileNameWithoutExtension(icon.FullPath));
                var destination = FreePath(folder, stem, Path.GetExtension(icon.FullPath));
                // A copy in use stays where it is. The shelf hides it behind the new one.
                if (copy || used.ContainsKey(icon.FullPath))
                {
                    File.Copy(icon.FullPath, destination);
                    edit.OnUndo(() => File.Delete(destination));
                }
                else
                {
                    File.Move(icon.FullPath, destination);
                    edit.OnUndo(() => File.Move(destination, icon.FullPath));
                }

                edit.Changed++;
            });
        }
    });

    private void Delete(
        Edit edit, IReadOnlyList<ShelfIcon> icons, IReadOnlyDictionary<string, IReadOnlyList<TargetItem>> used)
    {
        foreach (var icon in icons)
        {
            if (used.ContainsKey(icon.FullPath))
            {
                edit.Kept.Add(icon);
                continue;
            }

            Attempt(edit, icon.FullPath, () =>
            {
                var copies = UnusedCopies(icon, used);
                Recycle(edit, icon.FullPath);
                edit.Changed++;
                foreach (var copy in copies)
                {
                    Recycle(edit, copy);
                }
            });
        }
    }

    private void ImportFile(Edit edit, string source, string folder) => Attempt(edit, source, () =>
    {
        var icon = IconValidator.Validate(source);
        if (icon.Value is null)
        {
            edit.Failed.Add(new LibraryFailure(source, icon.Error));
            return;
        }

        var hash = IconShelfService.Hash(source);
        var length = new FileInfo(source).Length;
        if (Directory.EnumerateFiles(folder, "*.ico").Any(file =>
                new FileInfo(file).Length == length && IconShelfService.Hash(file) == hash))
        {
            edit.Known++;
            return;
        }

        var destination = FreePath(folder, Path.GetFileNameWithoutExtension(source), ".ico");
        File.Copy(source, destination);
        File.SetAttributes(destination, FileAttributes.Normal);
        edit.Collection = Path.GetFileName(folder);
        edit.Changed++;
        edit.OnUndo(() => File.Delete(destination));
    });

    /// <summary>Copies that were applied once and are free now. Left alone, they would bring a deleted icon back.</summary>
    private string[] UnusedCopies(ShelfIcon icon, IReadOnlyDictionary<string, IReadOnlyList<TargetItem>> used)
    {
        if (!Directory.Exists(paths.ImportedRoot) || IsInside(icon.FullPath, paths.ImportedRoot) ||
            IconShelfService.Hash(icon.FullPath) is not { } hash)
        {
            return [];
        }

        var length = new FileInfo(icon.FullPath).Length;
        // Another library icon with the same picture still owns the copies.
        var twin = Directory.EnumerateFiles(paths.LibraryRoot, "*.ico", SearchOption.AllDirectories).Any(file =>
            !string.Equals(file, icon.FullPath, StringComparison.OrdinalIgnoreCase) &&
            !IsInside(file, paths.ImportedRoot) &&
            new FileInfo(file).Length == length && IconShelfService.Hash(file) == hash);
        return twin
            ? []
            : Directory.EnumerateFiles(paths.ImportedRoot, "*.ico")
                .Where(file => !used.ContainsKey(file) &&
                    new FileInfo(file).Length == length && IconShelfService.Hash(file) == hash)
                .ToArray();
    }

    private IReadOnlyDictionary<string, IReadOnlyList<TargetItem>> DirectlyUsed()
    {
        var changes = new RestoreRecordStore(paths.RestoreStateFile).List();
        // Without the history there is no way to know what is in use, so nothing may change.
        return changes.Value is { } records
            ? IconShelfService.FilesInUse(records)
            : throw new EditException(changes.Error.Code, changes.Error.Detail ?? changes.Error.Message);
    }

    private void Recycle(Edit edit, string path)
    {
        var saved = SavedItem.Read(path);
        _recycle(path);
        edit.OnUndo(() => saved.Restore());
    }

    private string FolderOf(string collection)
    {
        var folder = Path.GetFullPath(Path.Combine(paths.LibraryRoot, collection));
        if (!string.Equals(folder, paths.LibraryRoot, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(Path.GetDirectoryName(folder), Path.GetFullPath(paths.LibraryRoot), StringComparison.OrdinalIgnoreCase))
        {
            throw new EditException(ErrorCode.InvalidArgument, folder);
        }

        if (string.Equals(collection, IconLibraryPaths.ImportedFolderName, StringComparison.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(folder);
        }

        return Directory.Exists(folder) ? folder : throw new EditException(ErrorCode.PathNotFound, folder);
    }

    private static void RefuseImported(string collection)
    {
        if (collection.Length == 0 ||
            string.Equals(collection, IconLibraryPaths.ImportedFolderName, StringComparison.OrdinalIgnoreCase))
        {
            throw new EditException(ErrorCode.InUse, collection);
        }
    }

    private static string NewPath(string folder, string name, string extension, string? except = null)
    {
        var clean = name.Trim();
        if (clean.Length == 0 || clean.StartsWith('.') || clean.EndsWith('.') || clean.IndexOfAny(InvalidCharacters) >= 0)
        {
            throw new EditException(ErrorCode.InvalidArgument, name);
        }

        var path = Path.Combine(folder, clean + extension);
        return Path.Exists(path) && !string.Equals(path, except, StringComparison.OrdinalIgnoreCase)
            ? throw new EditException(ErrorCode.AlreadyExists, path)
            : path;
    }

    private static string FreePath(string folder, string stem, string extension)
    {
        var path = Path.Combine(folder, stem + extension);
        for (var number = 2; Path.Exists(path); number++)
        {
            path = Path.Combine(folder, $"{stem} ({number}){extension}");
        }

        return path;
    }

    private static bool IsInside(string path, string folder) =>
        (Path.GetFullPath(path) + Path.DirectorySeparatorChar).StartsWith(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static void MoveFolder(string from, string to)
    {
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            // Windows sees both names as the same folder when only the case changes.
            var between = from + "." + Guid.NewGuid().ToString("N");
            Directory.Move(from, between);
            from = between;
        }

        Directory.Move(from, to);
    }

    private static void RemoveIfEmpty(string folder)
    {
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }

    private static void Attempt(Edit edit, string path, Action change)
    {
        try
        {
            change();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            edit.Failed.Add(new LibraryFailure(path, ErrorOf(ex)));
        }
    }

    private static OperationResult<LibraryEdit> Run(Action<Edit> change)
    {
        var edit = new Edit();
        try
        {
            change(edit);
            return OperationResult<LibraryEdit>.Success(edit.Finish());
        }
        catch (EditException ex)
        {
            return OperationResult<LibraryEdit>.Failure(new IconReplacerError(
                ex.Code, "The library could not be changed.", ex.Message));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing stays half done.
            var left = edit.TryRevert();
            return OperationResult<LibraryEdit>.Failure(left ?? ErrorOf(ex));
        }
    }

    private static IconReplacerError ErrorOf(Exception ex) => new(
        ex switch
        {
            UnauthorizedAccessException => ErrorCode.PermissionDenied,
            FileNotFoundException or DirectoryNotFoundException => ErrorCode.PathNotFound,
            _ => ErrorCode.Unknown
        },
        "The library could not be changed.",
        ex.Message);

    private sealed class EditException(ErrorCode code, string message) : Exception(message)
    {
        public ErrorCode Code { get; } = code;
    }

    private sealed class Edit
    {
        private readonly Stack<Action> _undo = new();

        public int Changed { get; set; }

        public int Known { get; set; }

        public List<ShelfIcon> Kept { get; } = [];

        public List<LibraryFailure> Failed { get; } = [];

        public string? Collection { get; set; }

        public void OnUndo(Action step) => _undo.Push(step);

        public LibraryEdit Finish() => new(Changed, Known, Kept, Failed, Collection, _undo.Count == 0 ? null : Revert);

        public IconReplacerError? TryRevert()
        {
            try
            {
                Revert();
                return null;
            }
            catch (IOException ex)
            {
                return new IconReplacerError(
                    ErrorCode.PartialFailure, "The library could not be changed or put back.", ex.Message);
            }
        }

        private void Revert()
        {
            // Put back all that can be put back, then report the first problem.
            Exception? problem = null;
            while (_undo.TryPop(out var step))
            {
                try
                {
                    step();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problem ??= ex;
                }
            }

            if (problem is not null)
            {
                throw new IOException(problem.Message, problem);
            }
        }
    }

    /// <summary>The contents of a deleted file or folder, so undo does not depend on the Recycle Bin.</summary>
    private sealed class SavedItem(
        IReadOnlyList<(string Path, FileAttributes Attributes)> folders,
        IReadOnlyList<(string Path, FileAttributes Attributes, DateTime Written, byte[] Bytes)> files)
    {
        public static SavedItem Read(string path)
        {
            if (File.Exists(path))
            {
                return new SavedItem([], [ReadFile(path)]);
            }

            var folders = Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories).Prepend(path);
            return new SavedItem(
                folders.Select(folder => (folder, File.GetAttributes(folder))).ToArray(),
                Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Select(ReadFile).ToArray());
        }

        public void Restore()
        {
            foreach (var (path, _) in folders)
            {
                Directory.CreateDirectory(path);
            }

            foreach (var (path, attributes, written, bytes) in files)
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                {
                    file.Write(bytes);
                }

                File.SetLastWriteTimeUtc(path, written);
                File.SetAttributes(path, attributes);
            }

            foreach (var (path, attributes) in folders)
            {
                File.SetAttributes(path, attributes);
            }
        }

        private static (string, FileAttributes, DateTime, byte[]) ReadFile(string path) =>
            (path, File.GetAttributes(path), File.GetLastWriteTimeUtc(path), File.ReadAllBytes(path));
    }
}
