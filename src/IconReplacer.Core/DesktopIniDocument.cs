using System.Globalization;
using System.Text;

namespace IconReplacer.Core;

public sealed class DesktopIniDocument
{
    public const string ShellClassInfoSection = ".ShellClassInfo";

    // desktop.ini belongs to the user and Windows: lines this class does not understand are written back as read.
    private readonly List<string> _preamble = [];
    private readonly List<Section> _sections = [];

    private DesktopIniDocument()
    {
    }

    public static DesktopIniDocument Empty()
    {
        return new DesktopIniDocument();
    }

    public static DesktopIniDocument Load(string path)
    {
        var document = Empty();
        if (!File.Exists(path))
        {
            return document;
        }

        Section? current = null;
        using var reader = new StringReader(Decode(File.ReadAllBytes(path)));
        while (reader.ReadLine() is { } rawLine)
        {
            var line = rawLine.Trim();
            if (line.StartsWith('[') && line.EndsWith(']') && line.Length > 2)
            {
                current = document.EnsureSection(line[1..^1]);
                continue;
            }

            var separatorIndex = line.StartsWith(';') ? -1 : line.IndexOf('=');
            if (current is null)
            {
                document._preamble.Add(rawLine);
            }
            else if (separatorIndex <= 0)
            {
                current.Lines.Add(new Line(null, null, rawLine));
            }
            else
            {
                current.Set(line[..separatorIndex].Trim(), line[(separatorIndex + 1)..].Trim(), rawLine);
            }
        }

        return document;
    }

    public string? GetValue(string section, string key)
    {
        return FindSection(section)?.Lines.FirstOrDefault(line => line.HasKey(key))?.Value;
    }

    public IReadOnlyDictionary<string, string?> CaptureValues(string section, params string[] keys)
    {
        return keys.ToDictionary(
            key => key,
            key => GetValue(section, key),
            StringComparer.OrdinalIgnoreCase);
    }

    public void SetValue(string section, string key, string value)
    {
        EnsureSection(section).Set(key, value, $"{key}={value}");
    }

    public void RemoveValue(string section, string key)
    {
        var target = FindSection(section);
        if (target is null || target.Lines.RemoveAll(line => line.HasKey(key)) == 0)
        {
            return;
        }

        if (target.Lines.All(line => string.IsNullOrWhiteSpace(line.Text)))
        {
            _sections.Remove(target);
        }
    }

    public bool HasAnyValues => _sections.Any(section => section.Lines.Any(line => line.Key is not null));

    public bool HasUnmanagedText =>
        _preamble.Concat(_sections.SelectMany(section => section.Lines)
                .Where(line => line.Key is null)
                .Select(line => line.Text))
            .Any(text => !string.IsNullOrWhiteSpace(text));

    public void Save(string path)
    {
        var builder = new StringBuilder();
        foreach (var line in _preamble)
        {
            builder.AppendLine(line);
        }

        var previousEndedBlank = true;
        foreach (var section in _sections)
        {
            if (!previousEndedBlank)
            {
                builder.AppendLine();
            }

            builder.Append('[').Append(section.Name).AppendLine("]");
            foreach (var line in section.Lines)
            {
                builder.AppendLine(line.Text);
            }

            previousEndedBlank = section.Lines.Count > 0 && string.IsNullOrWhiteSpace(section.Lines[^1].Text);
        }

        File.WriteAllText(path, builder.ToString(), Encoding.Unicode);
    }

    private static string Decode(byte[] bytes)
    {
        try
        {
            // StreamReader honors a byte order mark and otherwise applies the strict UTF-8 fallback given here.
            using var reader = new StreamReader(
                new MemoryStream(bytes),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            // Without a BOM, Explorer reads desktop.ini in the system ANSI code page.
            var ansi = CodePagesEncodingProvider.Instance.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage)
                ?? Encoding.Latin1;
            return ansi.GetString(bytes);
        }
    }

    private Section? FindSection(string name)
    {
        return _sections.FirstOrDefault(section => string.Equals(section.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private Section EnsureSection(string name)
    {
        var section = FindSection(name);
        if (section is null)
        {
            section = new Section(name);
            _sections.Add(section);
        }

        return section;
    }

    private sealed record Line(string? Key, string? Value, string Text)
    {
        public bool HasKey(string key) => string.Equals(Key, key, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class Section(string name)
    {
        public string Name { get; } = name;

        public List<Line> Lines { get; } = [];

        public void Set(string key, string value, string text)
        {
            var index = Lines.FindIndex(line => line.HasKey(key));
            if (index >= 0)
            {
                Lines[index] = new Line(key, value, text);
                return;
            }

            var insertAt = Lines.Count;
            while (insertAt > 0 && string.IsNullOrWhiteSpace(Lines[insertAt - 1].Text))
            {
                insertAt--;
            }

            Lines.Insert(insertAt, new Line(key, value, text));
        }
    }
}
