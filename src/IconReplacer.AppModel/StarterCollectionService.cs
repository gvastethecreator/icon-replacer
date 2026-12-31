using IconReplacer.Core;

namespace IconReplacer.AppModel;

/// <summary>Copies the bundled collections into the library. Never replaces a file that is already there.</summary>
public sealed class StarterCollectionService
{
    public static readonly IReadOnlyList<string> CollectionNames = ["Colors", "Symbols"];

    public static bool LibraryIsEmpty(IconLibraryPaths paths) =>
        !Directory.Exists(paths.LibraryRoot) ||
        !Directory.EnumerateFiles(paths.LibraryRoot, "*.ico", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint
        }).Any();

    public OperationResult<int> Add(string bundledRoot, IconLibraryPaths paths)
    {
        try
        {
            var added = 0;
            foreach (var name in CollectionNames)
            {
                var destination = Directory.CreateDirectory(Path.Combine(paths.LibraryRoot, name)).FullName;
                if (File.GetAttributes(destination).HasFlag(FileAttributes.ReparsePoint))
                {
                    return Failure(ErrorCode.UnsupportedTarget, new IOException(destination));
                }
                foreach (var source in Directory.EnumerateFiles(Path.Combine(bundledRoot, name), "*.ico"))
                {
                    var target = Path.Combine(destination, Path.GetFileName(source));
                    if (File.Exists(target))
                    {
                        continue;
                    }

                    File.Copy(source, target);
                    added++;
                }
            }

            return OperationResult<int>.Success(added);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failure(ErrorCode.PermissionDenied, ex);
        }
        catch (IOException ex)
        {
            return Failure(ErrorCode.Unknown, ex);
        }
    }

    private static OperationResult<int> Failure(ErrorCode code, Exception exception) =>
        OperationResult<int>.Failure(new IconReplacerError(
            code, "The starter icons could not be added.", exception.Message));
}
