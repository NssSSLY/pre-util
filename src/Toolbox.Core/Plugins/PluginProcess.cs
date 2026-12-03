using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Toolbox.Protocol;

namespace Toolbox.Core.Plugins;

public sealed class PluginException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>调用过程中的回调：进度（0-100 或 null 表示不确定）与日志。</summary>
public sealed class InvokeCallbacks
{
    public Action<double?, string?>? OnProgress { get; init; }
    public Action<string, string>? OnLog { get; init; }
}

/// <summary>一个运行中的插件进程，封装 stdio JSON-RPC。</summary>
public sealed class PluginProcess : IAsyncDisposable
{
    private readonly Process _process;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<long, PendingCall> _pending = new();
    private readonly Queue<string> _stderrTail = new();
    private long _nextId;
    private int _disposed;

    public PluginDescriptor Plugin { get; }
    public DateTime StartedAt { get; } = DateTime.Now;
    public int ActiveCalls => _pending.Count;
    public bool HasExited => _process.HasExited;
    public event Action<PluginProcess>? Exited;
    /// <summary>不属于任何调用的日志（stderr、启动阶段输出）。</summary>
    public event Action<string, string>? Log;

    private PluginProcess(PluginDescriptor plugin, Process process)
    {
        Plugin = plugin;
        _process = process;
    }

    public static async Task<PluginProcess> StartAsync(PluginDescriptor plugin, ProcessStartInfo psi, AppPaths paths, CancellationToken ct)
    {
        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        try
        {
            if (!process.Start()) throw new PluginException(RpcErrorCodes.Internal, "插件进程启动失败");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new PluginException(RpcErrorCodes.Internal, $"无法启动插件进程：{ex.Message}");
        }

        var pp = new PluginProcess(plugin, process);
        process.StandardInput.NewLine = "\n";
        process.StandardInput.AutoFlush = false;
        _ = Task.Run(pp.ReadStdoutLoopAsync);
        _ = Task.Run(pp.ReadStderrLoopAsync);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, plugin.Manifest.Lifecycle.StartTimeoutSec)));
            await pp.RequestAsync(RpcMethods.Initialize, new JsonObject
            {
                ["protocol"] = RpcMethods.ProtocolVersion,
                ["pluginId"] = plugin.Id,
                ["dataDir"] = paths.PluginDataDir(plugin.Id),
                ["tempDir"] = paths.TempDir,
            }, null, timeout.Token).ConfigureAwait(false);
        }
        catch
        {
            await pp.DisposeAsync().ConfigureAwait(false);
            throw;
        }
        return pp;
    }

    public async Task<JsonNode?> InvokeAsync(string action, JsonObject args, InvokeCallbacks? callbacks, CancellationToken ct)
    {
        var parameters = new JsonObject { ["action"] = action, ["args"] = args };
        return await RequestAsync(RpcMethods.Invoke, parameters, callbacks, ct).ConfigureAwait(false);
    }

    private async Task<JsonNode?> RequestAsync(string method, JsonObject parameters, InvokeCallbacks? callbacks, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref _nextId);
        var call = new PendingCall(callbacks);
        _pending[id] = call;

        try
        {
            await SendAsync(new RpcMessage { Id = id, Method = method, Params = parameters }).ConfigureAwait(false);
            await using (ct.Register(() =>
                         {
                             // 通知插件取消，同时立即结束等待。
                             _ = SendAsync(new RpcMessage { Method = RpcMethods.Cancel, Params = new JsonObject { ["id"] = id } });
                             call.Tcs.TrySetCanceled(ct);
                         }).ConfigureAwait(false))
            {
                return await call.Tcs.Task.ConfigureAwait(false);
            }
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private async Task SendAsync(RpcMessage message)
    {
        if (_process.HasExited) throw new PluginException(RpcErrorCodes.Internal, "插件进程已退出");
        var json = JsonSerializer.Serialize(message, ProtocolJsonContext.Default.RpcMessage);
        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await _process.StandardInput.WriteLineAsync(json).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync().ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw new PluginException(RpcErrorCodes.Internal, $"写入插件失败：{ex.Message}");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReadStdoutLoopAsync()
    {
        try
        {
            while (await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                RpcMessage? msg = null;
                try { msg = JsonSerializer.Deserialize(line, ProtocolJsonContext.Default.RpcMessage); }
                catch (JsonException) { /* 非协议输出 */ }

                if (msg is null) { Broadcast("stdout", line); continue; }
                Dispatch(msg);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { }

        // 输出流结束 = 进程退出
        try { await _process.WaitForExitAsync().ConfigureAwait(false); } catch { }
        var code = SafeExitCode();
        var tail = string.Join(Environment.NewLine, _stderrTail);
        var error = new PluginException(RpcErrorCodes.Internal,
            $"插件进程已退出（代码 {code}）" + (tail.Length > 0 ? Environment.NewLine + tail : ""));
        foreach (var kv in _pending) kv.Value.Tcs.TrySetException(error);
        Exited?.Invoke(this);
    }

    private async Task ReadStderrLoopAsync()
    {
        try
        {
            while (await _process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                lock (_stderrTail)
                {
                    _stderrTail.Enqueue(line);
                    while (_stderrTail.Count > 20) _stderrTail.Dequeue();
                }
                Broadcast("stderr", line);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    private void Dispatch(RpcMessage msg)
    {
        if (msg.Method is { } method)
        {
            var p = msg.Params;
            PendingCall? target = null;
            if (p?["id"] is JsonValue idv && idv.TryGetValue<long>(out var cid)) _pending.TryGetValue(cid, out target);

            switch (method)
            {
                case RpcMethods.Progress:
                    double? percent = p?["percent"] is JsonValue pv && pv.TryGetValue<double>(out var d) ? d : null;
                    var message = p?["message"]?.GetValue<string>();
                    if (target is not null) target.Callbacks?.OnProgress?.Invoke(percent, message);
                    else foreach (var c in _pending.Values) c.Callbacks?.OnProgress?.Invoke(percent, message);
                    break;
                case RpcMethods.Log:
                    var level = p?["level"]?.GetValue<string>() ?? "info";
                    var text = p?["text"]?.GetValue<string>() ?? "";
                    if (target is not null) target.Callbacks?.OnLog?.Invoke(level, text);
                    else Broadcast(level, text);
                    break;
            }
            return;
        }

        if (msg.Id is { } id && _pending.TryGetValue(id, out var call))
        {
            if (msg.Error is { } err) call.Tcs.TrySetException(new PluginException(err.Code, err.Message));
            else call.Tcs.TrySetResult(msg.Result);
        }
    }

    private void Broadcast(string level, string text)
    {
        Log?.Invoke(level, text);
        foreach (var c in _pending.Values) c.Callbacks?.OnLog?.Invoke(level, text);
    }

    private int SafeExitCode()
    {
        try { return _process.ExitCode; } catch { return -1; }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        try
        {
            if (!_process.HasExited)
            {
                try { await SendAsync(new RpcMessage { Method = RpcMethods.Shutdown }).ConfigureAwait(false); } catch { }
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await _process.WaitForExitAsync(cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { _process.Kill(entireProcessTree: true); }
            }
        }
        catch { /* 尽力而为 */ }
        finally
        {
            _process.Dispose();
            _writeLock.Dispose();
        }
    }

    private sealed class PendingCall(InvokeCallbacks? callbacks)
    {
        public InvokeCallbacks? Callbacks { get; } = callbacks;
        public TaskCompletionSource<JsonNode?> Tcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
