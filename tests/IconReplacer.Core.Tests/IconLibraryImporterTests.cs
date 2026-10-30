using IconReplacer.Core;

namespace IconReplacer.Core.Tests;

public sealed class IconLibraryImporterTests
{
    [Fact]
    public void ImportCopiesValidIconIntoImportedFolder()
    {
        using var temp = new TempDirectory();
        var source = temp.PathFor("source", "Project Icon.ico");
        TestIconFactory.WriteValidIcon(source);
        var paths = IconLibraryPaths.FromRoots(temp.PathFor("user"), temp.PathFor("appdata")).Value!;

        var result = new IconLibraryImporter().Import(source, paths);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value);
        Assert.StartsWith(paths.ImportedRoot, result.Value.FullPath, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(result.Value.FullPath));
        Assert.Equal("Imported", result.Value.Category?.Name);
    }

    [Theory]
    [InlineData("same")]
    [InlineData("different")]
    public void ImportDedupesByHash(string preferredName)
    {
        using var temp = new TempDirectory();
        var source = temp.PathFor("source", "same.ico");
        TestIconFactory.WriteValidIcon(source);
        var paths = IconLibraryPaths.FromRoots(temp.PathFor("user"), temp.PathFor("appdata")).Value!;
        var importer = new IconLibraryImporter();

        var first = importer.Import(source, paths, preferredName: "same");
        var second = importer.Import(source, paths, preferredName);

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        Assert.Equal(first.Value!.FullPath, second.Value!.FullPath);
        Assert.Single(Directory.EnumerateFiles(paths.ImportedRoot, "*.ico"));
    }

    [Fact]
    public void ImportPreservesOccupiedDestinationAndDedupesSuffixedCopy()
    {
        using var temp = new TempDirectory();
        var source = temp.PathFor("source", "same.ico");
        TestIconFactory.WriteValidIcon(source);
        var paths = IconLibraryPaths.FromRoots(temp.PathFor("user"), temp.PathFor("appdata")).Value!;
        var importer = new IconLibraryImporter();

        var first = importer.Import(source, paths, preferredName: "first");
        Assert.True(first.Succeeded);
        TestIconFactory.WriteValidIcon(first.Value!.FullPath, width: 16, height: 16);
        var occupiedContents = File.ReadAllBytes(first.Value.FullPath);

        var replacement = importer.Import(source, paths, preferredName: "first");
        var second = importer.Import(source, paths, preferredName: "second");

        Assert.True(replacement.Succeeded);
        Assert.True(second.Succeeded);
        Assert.EndsWith("-1.ico", replacement.Value!.FullPath, StringComparison.Ordinal);
        Assert.Equal(replacement.Value.FullPath, second.Value!.FullPath);
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(second.Value.FullPath));
        Assert.Equal(occupiedContents, File.ReadAllBytes(first.Value.FullPath));
        Assert.Equal(2, Directory.EnumerateFiles(paths.ImportedRoot, "*.ico").Count());
    }

    [Fact]
    public void ImportRejectsInvalidIconBeforeCopy()
    {
        using var temp = new TempDirectory();
        var source = temp.PathFor("source", "bad.ico");
        TestIconFactory.WritePngHeader(source);
        var paths = IconLibraryPaths.FromRoots(temp.PathFor("user"), temp.PathFor("appdata")).Value!;

        var result = new IconLibraryImporter().Import(source, paths);

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCode.InvalidIcon, result.Error.Code);
        Assert.False(Directory.Exists(paths.ImportedRoot));
    }
}
