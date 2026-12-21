using System.IO;
using System.Text.Json;
using AntigravityPatch.Themes;

namespace AntigravityPatch.Services;

public sealed record AppSettings(
    string ThemeId = ThemeCatalog.DefaultThemeId,
    bool IsLightTheme = false,
    bool WeatherAnimationEnabled = true);

/// <summary>
/// Сохраняет настройки оформления (тема, тёмный/светлый режим, анимация частиц)
/// в <c>%LocalAppData%\AntigravityPatch\settings.json</c>.
/// </summary>
public static class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string DefaultSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AntigravityPatch",
        "settings.json");

    public static AppSettings Load(string? filePath = null)
    {
        string path = filePath ?? DefaultSettingsPath;
        try
        {
            if (!File.Exists(path))
                return new AppSettings();

            string json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
                return new AppSettings();

            string validThemeId = ThemeCatalog.FindById(loaded.ThemeId).Id;
            return loaded with { ThemeId = validThemeId };
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings, string? filePath = null)
    {
        string path = filePath ?? DefaultSettingsPath;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Не прерываем закрытие приложения, если запись настроек недоступна.
        }
    }
}
