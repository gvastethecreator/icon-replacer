using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using IconReplacer.Core;

namespace IconReplacer.App;

public enum AppThemePreference
{
    System,
    Light,
    Dark
}

/// <summary>%APPDATA%\Icon Replacer\preferences.json. The Explorer extension reads Language from the same file.</summary>
public sealed record Preferences
{
    public string? Theme { get; init; }

    /// <summary>"en" or "es" once the person has chosen; empty while it follows Windows.</summary>
    public string? Language { get; init; }

    public double IconSize { get; init; } = 64;

    public double CollectionsWidth { get; init; } = 216;

    public bool StarterIconsOffered { get; init; }

    [JsonIgnore]
    public AppThemePreference ThemeChoice =>
        Enum.TryParse<AppThemePreference>(Theme, ignoreCase: true, out var theme) ? theme : AppThemePreference.System;

    [JsonIgnore]
    public bool Spanish => (Language ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "es";

    public static Preferences Load(IconLibraryPaths paths)
    {
        try
        {
            return JsonSerializer.Deserialize(
                File.ReadAllText(FileIn(paths)), PreferencesJson.Default.Preferences) ?? new Preferences();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new Preferences();
        }
    }

    public void Save(IconLibraryPaths paths)
    {
        try
        {
            Directory.CreateDirectory(paths.AppDataRoot);
            File.WriteAllText(FileIn(paths), JsonSerializer.Serialize(this, PreferencesJson.Default.Preferences));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A preference that cannot be saved still applies until the app closes.
        }
    }

    private static string FileIn(IconLibraryPaths paths) => Path.Combine(paths.AppDataRoot, "preferences.json");
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Preferences))]
internal partial class PreferencesJson : JsonSerializerContext;
