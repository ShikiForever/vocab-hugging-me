using System.IO;
using System.Text.Json;
using VocabHuggingMe.Models;

namespace VocabHuggingMe.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
        PropertyNameCaseInsensitive = true
    };

    public string DataDirectory { get; }
    public string SettingsPath { get; }
    public AppConfig Config { get; private set; }

    public SettingsService()
    {
        DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "VocabHuggingMeWpf");
        Directory.CreateDirectory(DataDirectory);
        SettingsPath = Path.Combine(DataDirectory, "settings.json");
        Config = Load();
    }

    private AppConfig Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (loaded is not null)
                {
                    loaded.StarredWords ??= [];
                    loaded.LearnedWords ??= [];
                    loaded.Folders ??= ["默认收藏"];
                    loaded.FolderMarks ??= [];
                    loaded.SelectedBooks ??= [];
                    if (!Enum.IsDefined(loaded.Style)) loaded.Style = OverlayVisualStyle.CrystalGlass;
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupted file.
        }
        return new AppConfig();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Config, JsonOptions));
            File.Move(tmp, SettingsPath, overwrite: true);
        }
        catch
        {
            // Keep app running even if transient IO lock occurs.
        }
    }
}
