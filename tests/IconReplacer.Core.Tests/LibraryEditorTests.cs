using IconReplacer.AppModel;
using IconReplacer.Core;

namespace IconReplacer.Core.Tests;

public sealed class LibraryEditorTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly IconLibraryPaths _paths;
    private readonly LibraryEditor _editor;

    public LibraryEditorTests()
    {
        _paths = IconLibraryPaths.FromRoots(_temp.PathFor("user"), _temp.PathFor("appdata")).Value!;
        _editor = new LibraryEditor(_paths, DeleteForGood);
        TestIconFactory.WriteValidIcon(InLibrary("Work", "star.ico"), 32);
        TestIconFactory.WriteValidIcon(InLibrary("Work", "moon.ico"), 48);
        TestIconFactory.WriteValidIcon(InLibrary("Home", "sun.ico"), 64);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void AFolderKeepsItsIconWhateverHappensToTheLibrary()
    {
        var folder = _temp.PathFor("Project");
        Directory.CreateDirectory(folder);
        var applied = new IconApplyService().Apply(folder, InLibrary("Work", "star.ico"), _paths).Value!;
        var inUse = applied.RestoreRecord.AppliedIconPath;

        var copied = _editor.Copy([Shelf("Star")], "Home").Value!;
        Assert.Equal(2, Assert.Single(Load().Duplicates).Count);
        copied.Undo!();
        Assert.Empty(Load().Duplicates);
        var source = Shelf("Star");
        var transfer = _editor.Move([source], "Home");
        Assert.True(transfer.Succeeded);
        Assert.Equal(Shelf("Star").FullPath, transfer.Value!.Moved[source.FullPath]);
        Assert.True(_editor.DeleteCollection("Home").Succeeded);
        Assert.False(Directory.Exists(InLibrary("Home")));

        var deletion = _editor.Delete([Shelf("Star")]).Value!;

        Assert.Single(deletion.Kept);
        Assert.Equal(0, deletion.Changed);
        Assert.True(File.Exists(inUse));
        Assert.Equal(ErrorCode.InUse, _editor.RenameIcon(Shelf("Star"), "Other").Error.Code);
        Assert.Equal(folder, Assert.Single(Load().UsedBy[inUse]).FullPath);

        var moved = _editor.Move([Shelf("Star")], "Work").Value!;
        Assert.Empty(moved.Moved);
        var copy = Shelf("Star").FullPath;
        var store = new RestoreRecordStore(_paths.RestoreStateFile);
        var relative = Path.GetRelativePath(folder, copy);
        var previous = new FolderRestoreSnapshot(true,
            new Dictionary<string, string?> { ["IconResource"] = $"{relative},0" }, null, null);
        Assert.True(store.Upsert(applied.RestoreRecord with { PreviousState = previous }).Succeeded);
        Assert.Empty(Load().Duplicates);
        Assert.Single(_editor.Delete([Shelf("Star")]).Value!.Kept);
        var next = new IconApplyService().Apply(folder, InLibrary("Work", "moon.ico"), _paths).Value!;
        Assert.DoesNotContain(copy, Load().UsedBy.Keys);
        Assert.Equal(folder, Assert.Single(Load().RestorableBy[copy]).FullPath);
        Assert.Empty(Load().RestorableBy[Shelf("Moon").FullPath]);
        Assert.Single(Load().UsedBy[Shelf("Moon").FullPath]);
        Assert.True(File.Exists(next.RestoreRecord.AppliedIconPath));
        Assert.Throws<IOException>(() => moved.Undo!());
        Assert.True(File.Exists(copy));
        Assert.True(File.Exists(inUse));
    }

    [Fact]
    public void UndoPutsEveryFileBack()
    {
        var notes = InLibrary("Work", "notes.txt");
        File.WriteAllText(notes, "mine");
        File.SetAttributes(notes, FileAttributes.Hidden);
        _ = Load(); // The first reading creates Imported.
        var before = Snapshot();

        foreach (var edit in new Func<OperationResult<LibraryEdit>>[]
        {
            () => _editor.CreateCollection("New"),
            () => _editor.RenameCollection("Work", "work"),
            () => _editor.RenameCollection("Work", "Office"),
            () => _editor.DeleteCollection("Work"),
            () => _editor.Delete([Shelf("Star"), Shelf("Sun")]),
            () => _editor.RenameIcon(Shelf("Star"), "Comet"),
            () => _editor.Move([Shelf("Star"), Shelf("Moon")], "Home"),
            () => _editor.Copy([Shelf("Star")], "Home")
        })
        {
            var result = edit();
            Assert.True(result.Succeeded, result.Error.Detail);
            Assert.Empty(result.Value!.Failed);
            Assert.NotEqual(before, Snapshot());

            result.Value.Undo!();

            Assert.Equal(before, Snapshot());
            Assert.True(File.GetAttributes(notes).HasFlag(FileAttributes.Hidden));
        }
    }

    [Fact]
    public void ImportTurnsAFolderIntoACollectionAndSkipsWhatIsThere()
    {
        TestIconFactory.WriteValidIcon(_temp.PathFor("Pack", "one.ico"), 16);
        TestIconFactory.WriteValidIcon(_temp.PathFor("Pack", "deep", "one.ico"), 24);
        File.WriteAllText(_temp.PathFor("Pack", "broken.ico"), "not an icon");

        var first = _editor.Import([_temp.PathFor("Pack")], null).Value!;
        var second = _editor.Import([_temp.PathFor("Pack")], null).Value!;

        Assert.Equal((2, 0, 1), (first.Changed, first.Known, first.Failed.Count));
        Assert.Equal((0, 2, 1), (second.Changed, second.Known, second.Failed.Count));
        Assert.True(File.Exists(InLibrary("Pack", "one (2).ico")));
        first.Undo!();
        Assert.False(Directory.Exists(InLibrary("Pack")));
    }

    [Fact]
    public void NamesNeverReplaceOrLeaveTheLibrary()
    {
        Assert.Equal(ErrorCode.AlreadyExists, _editor.CreateCollection("home").Error.Code);
        Assert.Equal(ErrorCode.AlreadyExists, _editor.RenameIcon(Shelf("Star"), "moon").Error.Code);
        Assert.Equal(ErrorCode.InvalidArgument, _editor.CreateCollection(@"..\outside").Error.Code);
        Assert.Equal(ErrorCode.InvalidArgument, _editor.Move([Shelf("Star")], @"..\outside").Error.Code);
        Assert.Equal(ErrorCode.InUse, _editor.DeleteCollection(IconLibraryPaths.ImportedFolderName).Error.Code);
        Assert.Equal(ErrorCode.InvalidArgument, _editor.DeleteCollection(".").Error.Code);
        Assert.Equal(ErrorCode.InvalidArgument, _editor.RenameCollection(@"Work\..", "Gone").Error.Code);
        Assert.True(File.Exists(InLibrary("Work", "moon.ico")));
    }

    private static void DeleteForGood(string path)
    {
        if (Directory.Exists(path))
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(path, recursive: true);
        }
        else
        {
            File.Delete(path);
        }
    }

    private IconShelfSnapshot Load() => new IconShelfService().Load(_paths).Value!;

    private ShelfIcon Shelf(string name) => Load().Icons.Single(icon => icon.Name == name);

    private string InLibrary(params string[] parts) => Path.Combine([_paths.LibraryRoot, .. parts]);

    private string Snapshot() => string.Join('\n', Directory
        .EnumerateFileSystemEntries(_paths.LibraryRoot, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(path => File.Exists(path) ? $"{path} {Convert.ToHexString(File.ReadAllBytes(path))}" : path));
}
