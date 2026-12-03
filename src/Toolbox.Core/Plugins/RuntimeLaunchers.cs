using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Toolbox.Core.Plugins;

public sealed class RuntimeNotFoundException(string message) : Exception(message);

/// <summary>把插件清单转换成进程启动信息。新增语言 = 新增一个实现。</summary>
public interface IRuntimeLauncher
{
    bool CanLaunch(string runtime);
    ProcessStartInfo CreateStartInfo(PluginDescriptor plugin, AppPaths paths);
}

public sealed class RuntimeLauncherSet(IEnumerable<IRuntimeLauncher> launchers)
{
    private readonly IReadOnlyList<IRuntimeLauncher> _launchers = launchers.ToList();

    public static RuntimeLauncherSet CreateDefault() =>
        new([new ExeLauncher(), new PythonLauncher(), new LuaLauncher()]);

    public ProcessStartInfo CreateStartInfo(PluginDescriptor plugin, AppPaths paths)
    {
        var launcher = _launchers.FirstOrDefault(l => l.CanLaunch(plugin.Manifest.Runtime))
                       ?? throw new RuntimeNotFoundException($"不支持的运行时类型：{plugin.Manifest.Runtime}");
        var psi = launcher.CreateStartInfo(plugin, paths);

        psi.WorkingDirectory = plugin.Directory;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardInput = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.StandardInputEncoding = new UTF8Encoding(false);
        psi.StandardOutputEncoding = Encoding.UTF8;
        psi.StandardErrorEncoding = Encoding.UTF8;
        psi.Environment["TOOLBOX_PLUGIN_ID"] = plugin.Id;
        psi.Environment["TOOLBOX_PLUGIN_DIR"] = plugin.Directory;
        psi.Environment["TOOLBOX_DATA_DIR"] = paths.PluginDataDir(plugin.Id);

        foreach (var a in plugin.Manifest.Args ?? []) psi.ArgumentList.Add(a);
        return psi;
    }

    internal static string ResolveEntry(PluginDescriptor plugin)
    {
        var entry = Path.GetFullPath(Path.Combine(plugin.Directory, plugin.Manifest.Entry));
        if (!File.Exists(entry))
            throw new RuntimeNotFoundException($"找不到插件入口文件：{entry}");
        return entry;
    }
}

/// <summary>exe / csharp：直接执行；csharp 的 .dll 入口通过 dotnet 运行。</summary>
public sealed class ExeLauncher : IRuntimeLauncher
{
    public bool CanLaunch(string runtime) => runtime is RuntimeKinds.Exe or RuntimeKinds.CSharp;

    public ProcessStartInfo CreateStartInfo(PluginDescriptor plugin, AppPaths paths)
    {
        var entry = RuntimeLauncherSet.ResolveEntry(plugin);
        ProcessStartInfo psi;
        if (entry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            var dotnet = DotnetRoot() is { } root ? Path.Combine(root, "dotnet.exe") : AppPaths.FindOnPath("dotnet")
                         ?? throw new RuntimeNotFoundException("运行 .dll 插件需要 .NET 运行时（dotnet）");
            psi = new ProcessStartInfo(dotnet);
            psi.ArgumentList.Add("exec");
            psi.ArgumentList.Add(entry);
        }
        else
        {
            psi = new ProcessStartInfo(entry);
        }

        // 非 AOT 的 C# 插件需要找到 .NET 运行时：把宿主正在使用的运行时传给子进程。
        if (plugin.Manifest.Runtime == RuntimeKinds.CSharp && DotnetRoot() is { } dr)
            psi.Environment["DOTNET_ROOT"] = dr;
        return psi;
    }

    /// <summary>宿主以 JIT 方式运行时，返回其 dotnet 根目录；AOT 宿主返回环境变量或 null。</summary>
    private static string? DotnetRoot()
    {
        var env = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrEmpty(env)) return env;
        try
        {
            // ...\dotnet\shared\Microsoft.NETCore.App\10.0.x\
            var rt = RuntimeEnvironment.GetRuntimeDirectory();
            if (string.IsNullOrEmpty(rt)) return null;
            var root = Path.GetFullPath(Path.Combine(rt, "..", "..", ".."));
            return File.Exists(Path.Combine(root, "dotnet.exe")) ? root : null;
        }
        catch { return null; }
    }
}

/// <summary>
/// python：优先使用 uv（自动管理解释器与依赖），否则回退到 PATH 中的 python。
/// </summary>
public sealed class PythonLauncher : IRuntimeLauncher
{
    public bool CanLaunch(string runtime) => runtime == RuntimeKinds.Python;

    public ProcessStartInfo CreateStartInfo(PluginDescriptor plugin, AppPaths paths)
    {
        var entry = RuntimeLauncherSet.ResolveEntry(plugin);
        var req = plugin.Manifest.Requires;
        ProcessStartInfo psi;

        var uv = paths.FindExecutable(Path.Combine("uv", "uv.exe"), "uv");
        if (uv is not null)
        {
            psi = new ProcessStartInfo(uv);
            psi.ArgumentList.Add("run");
            psi.ArgumentList.Add("--no-project");
            psi.ArgumentList.Add("--quiet");
            if (!string.IsNullOrWhiteSpace(req?.Python)) { psi.ArgumentList.Add("--python"); psi.ArgumentList.Add(req.Python); }
            foreach (var pkg in req?.Packages ?? []) { psi.ArgumentList.Add("--with"); psi.ArgumentList.Add(pkg); }
            psi.ArgumentList.Add("python");
        }
        else
        {
            if (req?.Packages is { Count: > 0 })
                throw new RuntimeNotFoundException("该插件需要安装 Python 依赖，请先把 uv 放到 runtimes/uv/uv.exe 或加入 PATH");
            var python = paths.FindExecutable(Path.Combine("python", "python.exe"), "python", "py")
                         ?? throw new RuntimeNotFoundException("未找到 Python，请安装 Python 3 或 uv");
            psi = new ProcessStartInfo(python);
        }

        psi.ArgumentList.Add("-u");
        psi.ArgumentList.Add(entry);
        psi.Environment["PYTHONUNBUFFERED"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";
        if (paths.SdkDir is { } sdk)
        {
            var sdkPy = Path.Combine(sdk, "python");
            var existing = Environment.GetEnvironmentVariable("PYTHONPATH");
            psi.Environment["PYTHONPATH"] = string.IsNullOrEmpty(existing) ? sdkPy : sdkPy + ";" + existing;
        }
        return psi;
    }
}

/// <summary>lua：使用 runtimes/lua/lua54.exe 或 PATH 中的 lua。</summary>
public sealed class LuaLauncher : IRuntimeLauncher
{
    public bool CanLaunch(string runtime) => runtime == RuntimeKinds.Lua;

    public ProcessStartInfo CreateStartInfo(PluginDescriptor plugin, AppPaths paths)
    {
        var entry = RuntimeLauncherSet.ResolveEntry(plugin);
        var lua = paths.FindExecutable(Path.Combine("lua", "lua54.exe"), "lua54", "lua", "lua5.4")
                  ?? paths.FindExecutable(Path.Combine("lua", "lua.exe"))
                  ?? throw new RuntimeNotFoundException("未找到 Lua 运行时，请把 lua54.exe 放到 runtimes/lua/ 或加入 PATH");

        var psi = new ProcessStartInfo(lua);
        psi.ArgumentList.Add(entry);
        var luaPath = $"{Path.Combine(plugin.Directory, "?.lua")};";
        if (paths.SdkDir is { } sdk) luaPath += $"{Path.Combine(sdk, "lua", "?.lua")};";
        psi.Environment["LUA_PATH"] = luaPath + ";";
        return psi;
    }
}
