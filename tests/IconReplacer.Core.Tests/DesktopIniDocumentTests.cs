using System.Text;
using IconReplacer.Core;

namespace IconReplacer.Core.Tests;

public sealed class DesktopIniDocumentTests
{
    [Fact]
    public void LoadReadsSectionsAndKeys()
    {
        using var temp = new TempDirectory();
        var path = temp.PathFor("desktop.ini");
        File.WriteAllText(
            path,
            """
            [.ShellClassInfo]
            InfoTip=Keep me
            IconFile=old.ico

            [Other]
            Value=yes
            """,
            Encoding.Unicode);

        var document = DesktopIniDocument.Load(path);

        Assert.Equal("Keep me", document.GetValue(".ShellClassInfo", "InfoTip"));
        Assert.Equal("old.ico", document.GetValue(".ShellClassInfo", "IconFile"));
        Assert.Equal("yes", document.GetValue("Other", "Value"));
    }

    [Fact]
    public void SavePreservesUnrelatedKeysWhenIconKeysChange()
    {
        using var temp = new TempDirectory();
        var path = temp.PathFor("desktop.ini");
        File.WriteAllText(
            path,
            """
            [.ShellClassInfo]
            InfoTip=Keep me
            IconFile=old.ico
            """,
            Encoding.Unicode);

        var document = DesktopIniDocument.Load(path);
        document.SetValue(".ShellClassInfo", "IconResource", "new.ico,0");
        document.RemoveValue(".ShellClassInfo", "IconFile");
        document.Save(path);

        var saved = DesktopIniDocument.Load(path);

        Assert.Equal("Keep me", saved.GetValue(".ShellClassInfo", "InfoTip"));
        Assert.Equal("new.ico,0", saved.GetValue(".ShellClassInfo", "IconResource"));
        Assert.Null(saved.GetValue(".ShellClassInfo", "IconFile"));
    }

    [Fact]
    public void SavePreservesCommentsUnknownLinesAndOrder()
    {
        using var temp = new TempDirectory();
        var path = temp.PathFor("desktop.ini");
        File.WriteAllLines(
            path,
            ["; written by another tool", "[ViewState]", "Mode=", "bare line", "", "[.ShellClassInfo]", "; keep", "InfoTip=Tip"],
            Encoding.Unicode);

        var document = DesktopIniDocument.Load(path);
        document.SetValue(".ShellClassInfo", "IconResource", "new.ico,0");
        document.Save(path);

        Assert.Equal(
            ["; written by another tool", "[ViewState]", "Mode=", "bare line", "", "[.ShellClassInfo]", "; keep", "InfoTip=Tip", "IconResource=new.ico,0"],
            File.ReadAllLines(path));
        Assert.True(document.HasUnmanagedText);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-8-no-bom")]
    [InlineData("utf-16")]
    [InlineData("ansi")]
    public void LoadKeepsNonAsciiValuesInAnyCommonEncoding(string encodingName)
    {
        using var temp = new TempDirectory();
        var path = temp.PathFor("desktop.ini");
        var encoding = encodingName switch
        {
            "utf-8" => new UTF8Encoding(true),
            "utf-8-no-bom" => new UTF8Encoding(false),
            "utf-16" => Encoding.Unicode,
            _ => Encoding.Latin1
        };
        File.WriteAllText(path, "[.ShellClassInfo]\r\nInfoTip=Caf\u00e9\r\n", encoding);

        var document = DesktopIniDocument.Load(path);

        Assert.Equal("Caf\u00e9", document.GetValue(".ShellClassInfo", "InfoTip"));
    }
}
