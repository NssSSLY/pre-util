using System.Text.Json;

namespace Toolbox.Core.Plugins;

/// <summary>一个已发现的插件：清单 + 所在目录。</summary>
public sealed class PluginDescriptor(PluginManifest manifest, string directory)
{
    public PluginManifest Manifest { get; } = manifest;
    public string Directory { get; } = directory;
    public string Id => Manifest.Id;

    public ActionDef? FindAction(string id)
        => Manifest.Actions.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
}

public sealed record PluginLoadError(string Path, string Message);

/// <summary>扫描插件目录并建立索引。</summary>
public sealed class PluginRegistry(AppPaths paths)
{
    public const string ManifestFileName = "plugin.json";

    private readonly List<PluginDescriptor> _plugins = [];
    private readonly List<PluginLoadError> _errors = [];

    public IReadOnlyList<PluginDescriptor> Plugins => _plugins;
    public IReadOnlyList<PluginLoadError> Errors => _errors;

    public PluginDescriptor? Find(string id)
        => _plugins.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public void Reload()
    {
        _plugins.Clear();
        _errors.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in paths.PluginSearchDirs)
        {
            if (!System.IO.Directory.Exists(root)) continue;
            foreach (var dir in System.IO.Directory.EnumerateDirectories(root))
            {
                var file = Path.Combine(dir, ManifestFileName);
                if (!File.Exists(file)) continue;
                try
                {
                    var manifest = JsonSerializer.Deserialize(File.ReadAllText(file), CoreJsonContext.Default.PluginManifest)
                                   ?? throw new InvalidDataException("清单为空");
                    Validate(manifest);
                    if (!seen.Add(manifest.Id)) continue; // 先找到的优先
                    _plugins.Add(new PluginDescriptor(manifest, dir));
                }
                catch (Exception ex)
                {
                    _errors.Add(new PluginLoadError(file, ex.Message));
                }
            }
        }

        _plugins.Sort((a, b) =>
        {
            var c = string.Compare(a.Manifest.Category, b.Manifest.Category, StringComparison.Ordinal);
            return c != 0 ? c : string.Compare(a.Manifest.Name, b.Manifest.Name, StringComparison.Ordinal);
        });
    }

    private static void Validate(PluginManifest m)
    {
        if (string.IsNullOrWhiteSpace(m.Id)) throw new InvalidDataException("缺少 id");
        if (string.IsNullOrWhiteSpace(m.Name)) throw new InvalidDataException("缺少 name");
        if (string.IsNullOrWhiteSpace(m.Runtime)) throw new InvalidDataException("缺少 runtime");
        if (string.IsNullOrWhiteSpace(m.Entry)) throw new InvalidDataException("缺少 entry");
        if (m.Actions.Count == 0) throw new InvalidDataException("至少需要一个 action");
        foreach (var a in m.Actions)
        {
            if (string.IsNullOrWhiteSpace(a.Id)) throw new InvalidDataException("action 缺少 id");
            if (string.IsNullOrWhiteSpace(a.Title)) a.Title = a.Id;
            foreach (var i in a.Inputs)
                if (string.IsNullOrWhiteSpace(i.Name)) throw new InvalidDataException($"action '{a.Id}' 存在缺少 name 的输入");
        }
    }
}
