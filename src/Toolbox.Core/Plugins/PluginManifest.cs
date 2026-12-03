using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Toolbox.Core.Plugins;

/// <summary>plugin.json 的数据模型。</summary>
public sealed class PluginManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "0.0.0";
    public string? Description { get; set; }
    public string? Author { get; set; }
    public string Category { get; set; } = "其他";
    /// <summary>图标：一个 emoji / 字符，或相对插件目录的图片路径。</summary>
    public string? Icon { get; set; }
    /// <summary>exe | csharp | python | lua</summary>
    public string Runtime { get; set; } = "";
    /// <summary>入口文件，相对插件目录。</summary>
    public string Entry { get; set; } = "";
    /// <summary>附加到入口后的命令行参数。</summary>
    public List<string>? Args { get; set; }
    public PluginRequirements? Requires { get; set; }
    public PluginLifecycle Lifecycle { get; set; } = new();
    /// <summary>form（宿主生成表单）| window（插件自带窗口，预留）</summary>
    public string Ui { get; set; } = "form";
    public List<ActionDef> Actions { get; set; } = [];
}

public sealed class PluginRequirements
{
    /// <summary>Python 版本约束，如 "&gt;=3.11"（交给 uv）。</summary>
    public string? Python { get; set; }
    /// <summary>Python 包（uv --with）。</summary>
    public List<string>? Packages { get; set; }
    /// <summary>外部工具，如 ffmpeg（由依赖管理器处理，预留）。</summary>
    public List<string>? Tools { get; set; }
}

public sealed class PluginLifecycle
{
    /// <summary>on-demand：空闲超时后退出；keep-alive：常驻直到宿主退出。</summary>
    public string Mode { get; set; } = "on-demand";
    public int IdleTimeoutSec { get; set; } = 60;
    /// <summary>启动握手超时（首次安装依赖可能较慢）。</summary>
    public int StartTimeoutSec { get; set; } = 300;

    [JsonIgnore] public bool KeepAlive => string.Equals(Mode, "keep-alive", StringComparison.OrdinalIgnoreCase);
}

public sealed class ActionDef
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public List<InputDef> Inputs { get; set; } = [];
    /// <summary>text | markdown | files | image | json</summary>
    public string Output { get; set; } = "text";
}

public sealed class InputDef
{
    public string Name { get; set; } = "";
    public string? Label { get; set; }
    /// <summary>text | multiline | number | bool | select | file | folder</summary>
    public string Type { get; set; } = "text";
    public string? Description { get; set; }
    public string? Placeholder { get; set; }
    public bool Required { get; set; }
    public bool Multiple { get; set; }
    public List<string>? Accept { get; set; }
    public List<string>? Options { get; set; }
    public JsonNode? Default { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public double? Step { get; set; }
}

public static class InputTypes
{
    public const string Text = "text";
    public const string Multiline = "multiline";
    public const string Number = "number";
    public const string Bool = "bool";
    public const string Select = "select";
    public const string File = "file";
    public const string Folder = "folder";
}

public static class RuntimeKinds
{
    public const string Exe = "exe";
    public const string CSharp = "csharp";
    public const string Python = "python";
    public const string Lua = "lua";
}
