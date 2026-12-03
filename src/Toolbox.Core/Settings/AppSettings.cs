using System.Text.Json;

namespace Toolbox.Core.Settings;

public sealed class AppSettings
{
    /// <summary>system | light | dark</summary>
    public string Theme { get; set; } = "system";
    /// <summary>是否启用 Mica 背景（Windows 11）。</summary>
    public bool UseMica { get; set; } = true;
    public List<string> Favorites { get; set; } = [];
}

public sealed class SettingsStore(AppPaths paths)
{
    public AppSettings Current { get; private set; } = new();

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(paths.SettingsFile))
                Current = JsonSerializer.Deserialize(File.ReadAllText(paths.SettingsFile), CoreJsonContext.Default.AppSettings) ?? new();
        }
        catch (Exception)
        {
            Current = new();
        }
        return Current;
    }

    public void Save()
    {
        var tmp = paths.SettingsFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Current, CoreJsonContext.Default.AppSettings));
        File.Move(tmp, paths.SettingsFile, overwrite: true);
    }
}
