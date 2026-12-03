namespace Toolbox.Core;

/// <summary>
/// 应用用到的所有路径。
/// 插件搜索顺序：程序目录/plugins → %LOCALAPPDATA%/Toolbox/plugins → 环境变量 TOOLBOX_PLUGINS → 开发仓库/plugins。
/// </summary>
public sealed class AppPaths
{
    public string BaseDir { get; }
    public string DataRoot { get; }
    /// <summary>开发时的仓库根目录（向上查找 Toolbox.sln），发布后通常为 null。</summary>
    public string? RepoRoot { get; }

    public string UserPluginsDir => Path.Combine(DataRoot, "plugins");
    public string LogsDir => Path.Combine(DataRoot, "logs");
    public string TempDir => Path.Combine(DataRoot, "temp");
    public string PluginDataRoot => Path.Combine(DataRoot, "plugin-data");
    public string SettingsFile => Path.Combine(DataRoot, "settings.json");

    public AppPaths(string? dataRoot = null)
    {
        BaseDir = AppContext.BaseDirectory;
        DataRoot = dataRoot
            ?? Environment.GetEnvironmentVariable("TOOLBOX_HOME")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Toolbox");
        RepoRoot = FindRepoRoot(BaseDir);

        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(UserPluginsDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(TempDir);
    }

    public IReadOnlyList<string> PluginSearchDirs
    {
        get
        {
            var dirs = new List<string> { Path.Combine(BaseDir, "plugins"), UserPluginsDir };
            var extra = Environment.GetEnvironmentVariable("TOOLBOX_PLUGINS");
            if (!string.IsNullOrWhiteSpace(extra))
                dirs.AddRange(extra.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            if (RepoRoot is not null) dirs.Add(Path.Combine(RepoRoot, "plugins"));
            return dirs.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    /// <summary>运行时目录（uv、lua、ffmpeg……），按优先级排列。</summary>
    public IReadOnlyList<string> RuntimeDirs
    {
        get
        {
            var dirs = new List<string> { Path.Combine(DataRoot, "runtimes"), Path.Combine(BaseDir, "runtimes") };
            if (RepoRoot is not null) dirs.Add(Path.Combine(RepoRoot, "runtimes"));
            return dirs;
        }
    }

    /// <summary>语言 SDK 目录（sdk/python、sdk/lua）。</summary>
    public string? SdkDir
    {
        get
        {
            var local = Path.Combine(BaseDir, "sdk");
            if (Directory.Exists(local)) return local;
            return RepoRoot is null ? null : Path.Combine(RepoRoot, "sdk");
        }
    }

    public string PluginDataDir(string pluginId)
    {
        var dir = Path.Combine(PluginDataRoot, pluginId);
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>在运行时目录与 PATH 中查找可执行文件。</summary>
    public string? FindExecutable(string relativeInRuntimes, params string[] pathCandidates)
    {
        foreach (var dir in RuntimeDirs)
        {
            var p = Path.Combine(dir, relativeInRuntimes);
            if (File.Exists(p)) return p;
        }
        foreach (var name in pathCandidates)
            if (FindOnPath(name) is { } found) return found;
        return null;
    }

    public static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        var exts = Path.HasExtension(fileName) ? [""] : new[] { ".exe", ".cmd", ".bat", "" };
        foreach (var dir in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var ext in exts)
            {
                try
                {
                    var full = Path.Combine(dir.Trim('"'), fileName + ext);
                    if (File.Exists(full)) return full;
                }
                catch (ArgumentException) { /* 非法 PATH 项 */ }
            }
        }
        return null;
    }

    private static string? FindRepoRoot(string start)
    {
        var dir = new DirectoryInfo(start);
        for (var i = 0; dir is not null && i < 8; i++, dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Toolbox.sln")) || File.Exists(Path.Combine(dir.FullName, "Toolbox.slnx")))
                return dir.FullName;
        return null;
    }
}
