using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Toolbox.Protocol;

namespace Toolbox.Sdk;

/// <summary>插件动作处理函数可抛出此异常，向宿主报告参数错误等可预期的失败。</summary>
public sealed class PluginError(string message, string code = RpcErrorCodes.Input) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>每次调用的上下文：进度、日志、取消。</summary>
public sealed class PluginContext
{
    private readonly ToolboxPlugin _plugin;
    private readonly long _id;

    internal PluginContext(ToolboxPlugin plugin, long id, CancellationToken token)
    {
        _plugin = plugin;
        _id = id;
        CancellationToken = token;
    }

    public CancellationToken CancellationToken { get; }
    public string DataDir => _plugin.DataDir;
    public string TempDir => _plugin.TempDir;

    /// <summary>报告进度。percent 为 null 表示不确定进度。</summary>
    public void Progress(double? percent, string? message = null)
        => _plugin.Notify(RpcMethods.Progress, new JsonObject { ["id"] = _id, ["percent"] = percent, ["message"] = message });

    public void Log(string text, string level = "info")
        => _plugin.Notify(RpcMethods.Log, new JsonObject { ["id"] = _id, ["level"] = level, ["text"] = text });
}

/// <summary>
/// C# 插件入口。用法：
/// <code>
/// await ToolboxPlugin.Create()
///     .Action("hello", (args, ctx) => Results.Text("hi"))
///     .RunAsync();
/// </code>
/// </summary>
public sealed class ToolboxPlugin
{
    private readonly Dictionary<string, Func<JsonObject, PluginContext, Task<JsonNode?>>> _actions = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<long, CancellationTokenSource> _running = new();
    private readonly Lock _writeLock = new();
    private readonly Stream _stdout;
    private readonly TextWriter _stderr;

    public string DataDir { get; private set; } = Environment.GetEnvironmentVariable("TOOLBOX_DATA_DIR") ?? Path.GetTempPath();
    public string TempDir { get; private set; } = Path.GetTempPath();

    private ToolboxPlugin()
    {
        // 协议独占真正的 stdout；插件代码里的 Console.WriteLine 会被重定向到 stderr（作为日志显示）。
        _stdout = Console.OpenStandardOutput();
        _stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
        Console.SetOut(_stderr);
        Console.SetError(_stderr);
    }

    public static ToolboxPlugin Create() => new();

    public ToolboxPlugin Action(string id, Func<JsonObject, PluginContext, Task<JsonNode?>> handler)
    {
        _actions[id] = handler;
        return this;
    }

    public ToolboxPlugin Action(string id, Func<JsonObject, PluginContext, JsonNode?> handler)
        => Action(id, (a, c) => Task.FromResult(handler(a, c)));

    public async Task<int> RunAsync()
    {
        using var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            RpcMessage? msg;
            try { msg = JsonSerializer.Deserialize(line, ProtocolJsonContext.Default.RpcMessage); }
            catch (JsonException ex) { _stderr.WriteLine($"无效消息：{ex.Message}"); continue; }
            if (msg?.Method is null) continue;

            switch (msg.Method)
            {
                case RpcMethods.Initialize:
                    if (msg.Params?.GetString("dataDir") is { } dd) DataDir = dd;
                    if (msg.Params?.GetString("tempDir") is { } td) TempDir = td;
                    Respond(msg.Id, new JsonObject { ["ok"] = true, ["protocol"] = RpcMethods.ProtocolVersion });
                    break;
                case RpcMethods.Invoke:
                    _ = Task.Run(() => HandleInvokeAsync(msg));
                    break;
                case RpcMethods.Cancel:
                    if (msg.Params?["id"] is JsonValue v && v.TryGetValue<long>(out var cid) && _running.TryGetValue(cid, out var cts))
                        cts.Cancel();
                    break;
                case RpcMethods.Shutdown:
                    foreach (var c in _running.Values) c.Cancel();
                    return 0;
                default:
                    if (msg.Id is not null) RespondError(msg.Id, RpcErrorCodes.UnknownMethod, $"未知方法：{msg.Method}");
                    break;
            }
        }
        return 0;
    }

    private async Task HandleInvokeAsync(RpcMessage msg)
    {
        var id = msg.Id ?? 0;
        var action = msg.Params?.GetString("action") ?? "";
        var args = msg.Params?["args"] as JsonObject ?? new JsonObject();

        if (!_actions.TryGetValue(action, out var handler))
        {
            RespondError(id, RpcErrorCodes.UnknownAction, $"未知动作：{action}");
            return;
        }

        using var cts = new CancellationTokenSource();
        _running[id] = cts;
        try
        {
            var result = await handler(args, new PluginContext(this, id, cts.Token)).ConfigureAwait(false);
            Respond(id, result);
        }
        catch (OperationCanceledException)
        {
            RespondError(id, RpcErrorCodes.Canceled, "已取消");
        }
        catch (PluginError ex)
        {
            RespondError(id, ex.Code, ex.Message);
        }
        catch (Exception ex)
        {
            _stderr.WriteLine(ex.ToString());
            RespondError(id, RpcErrorCodes.Internal, ex.Message);
        }
        finally
        {
            _running.TryRemove(id, out _);
        }
    }

    internal void Notify(string method, JsonObject parameters) => Write(new RpcMessage { Method = method, Params = parameters });
    private void Respond(long? id, JsonNode? result) => Write(new RpcMessage { Id = id, Result = result ?? JsonValue.Create(true) });
    private void RespondError(long? id, string code, string message) => Write(new RpcMessage { Id = id, Error = new RpcError { Code = code, Message = message } });

    private void Write(RpcMessage message)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, ProtocolJsonContext.Default.RpcMessage);
        lock (_writeLock)
        {
            _stdout.Write(bytes);
            _stdout.WriteByte((byte)'\n');
            _stdout.Flush();
        }
    }
}
