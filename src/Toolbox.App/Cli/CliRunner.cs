using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Toolbox.Core;
using Toolbox.Core.Jobs;
using Toolbox.Core.Plugins;

namespace Toolbox.App.Cli;

/// <summary>
/// 无界面命令行模式：
///   Toolbox.exe list
///   Toolbox.exe run &lt;pluginId&gt; &lt;actionId&gt; [--name value]...
/// </summary>
internal static partial class CliRunner
{
    private static readonly HashSet<string> Commands = new(StringComparer.OrdinalIgnoreCase) { "list", "run", "help", "--help", "-h" };

    public static bool IsCliCommand(string arg) => Commands.Contains(arg);

    public static int Run(string[] args)
    {
        if (!Console.IsOutputRedirected) AttachConsole(-1); // WinExe 默认没有控制台，非重定向时附着到父进程控制台
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            return RunAsync(args).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"错误：{ex.Message}");
            return 1;
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        await using var services = new ToolboxServices();
        switch (args[0].ToLowerInvariant())
        {
            case "list":
                foreach (var p in services.Registry.Plugins)
                {
                    Console.WriteLine($"{p.Id}  ({p.Manifest.Name}, {p.Manifest.Runtime})");
                    foreach (var a in p.Manifest.Actions)
                        Console.WriteLine($"    {a.Id,-16} {a.Title}  " + string.Join(' ', a.Inputs.Select(i => $"--{i.Name}{(i.Required ? "*" : "")}")));
                }
                foreach (var e in services.Registry.Errors) Console.Error.WriteLine($"[无效插件] {e.Path}: {e.Message}");
                return 0;

            case "run":
                return await RunToolAsync(services, args);

            default:
                PrintHelp();
                return 0;
        }
    }

    private static async Task<int> RunToolAsync(ToolboxServices services, string[] args)
    {
        if (args.Length < 3) { PrintHelp(); return 2; }
        var plugin = services.Registry.Find(args[1]) ?? throw new ArgumentException($"找不到插件：{args[1]}");
        var action = plugin.FindAction(args[2]) ?? throw new ArgumentException($"插件 {plugin.Id} 没有动作：{args[2]}");
        var input = ParseArgs(action, args.AsSpan(3));

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        var job = services.Jobs.Start(plugin, action, input);
        job.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Job.Message) && job.Message is { } m)
                Console.Error.WriteLine(job.Progress is { } p ? $"[{p,3:0}%] {m}" : $"[ .. ] {m}");
        };
        job.Logs.CollectionChanged += (_, e) =>
        {
            foreach (var item in e.NewItems ?? Array.Empty<object>()) Console.Error.WriteLine($"  | {item}");
        };
        using (cts.Token.Register(job.Cancel))
            await job.Completion;

        switch (job.Status)
        {
            case JobStatus.Succeeded:
                PrintResult(job.Result);
                return 0;
            case JobStatus.Canceled:
                Console.Error.WriteLine("已取消");
                return 130;
            default:
                Console.Error.WriteLine($"失败：{job.Error}");
                return 1;
        }
    }

    private static JsonObject ParseArgs(ActionDef action, ReadOnlySpan<string> rest)
    {
        var raw = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < rest.Length; i++)
        {
            if (!rest[i].StartsWith("--")) throw new ArgumentException($"无法识别的参数：{rest[i]}");
            var key = rest[i][2..];
            var value = i + 1 < rest.Length && !rest[i + 1].StartsWith("--") ? rest[++i] : "true";
            if (!raw.TryGetValue(key, out var list)) raw[key] = list = [];
            list.Add(value);
        }

        var obj = new JsonObject();
        foreach (var def in action.Inputs)
        {
            if (!raw.Remove(def.Name, out var values))
            {
                if (def.Default is not null) obj[def.Name] = def.Default.DeepClone();
                else if (def.Required) throw new ArgumentException($"缺少必填参数 --{def.Name}");
                continue;
            }
            obj[def.Name] = def.Type switch
            {
                InputTypes.Number => double.Parse(values[^1]),
                InputTypes.Bool => bool.Parse(values[^1]),
                InputTypes.File or InputTypes.Folder when def.Multiple => new JsonArray(values.Select(v => (JsonNode)Path.GetFullPath(v)).ToArray()),
                InputTypes.File or InputTypes.Folder => Path.GetFullPath(values[^1]),
                _ => values[^1],
            };
        }
        foreach (var (k, v) in raw) obj[k] = v[^1]; // 未声明的参数原样传递
        return obj;
    }

    private static void PrintResult(JsonNode? result)
    {
        if (result is not JsonObject o || o["type"]?.GetValue<string>() is not { } type)
        {
            Console.WriteLine(result?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "");
            return;
        }
        var value = o["value"];
        switch (type)
        {
            case "files":
                foreach (var f in value as JsonArray ?? []) Console.WriteLine(f?.ToString());
                break;
            case "json":
                Console.WriteLine(value?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                break;
            default:
                Console.WriteLine(value?.ToString());
                break;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            Toolbox 命令行
              Toolbox.exe list                                 列出所有插件与动作
              Toolbox.exe run <pluginId> <actionId> [--参数 值]  运行一个工具
            示例：
              Toolbox.exe run hello.csharp greet --name 世界
            """);
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);
}
