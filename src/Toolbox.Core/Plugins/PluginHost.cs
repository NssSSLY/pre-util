using System.Text.Json.Nodes;

namespace Toolbox.Core.Plugins;

/// <summary>
/// 插件进程池：按需启动、复用、空闲超时后退出。
/// </summary>
public sealed class PluginHost(AppPaths paths, RuntimeLauncherSet launchers) : IAsyncDisposable
{
    private readonly Dictionary<string, PluginProcess> _running = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SemaphoreSlim> _startLocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CancellationTokenSource> _idleTimers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();

    /// <summary>运行中的插件进程数量发生变化。</summary>
    public event Action? RunningChanged;

    public int RunningCount { get { lock (_lock) return _running.Count; } }

    public async Task<JsonNode?> InvokeAsync(PluginDescriptor plugin, string action, JsonObject args,
        InvokeCallbacks? callbacks, CancellationToken ct)
    {
        var process = await GetOrStartAsync(plugin, callbacks, ct).ConfigureAwait(false);
        CancelIdleTimer(plugin.Id);
        try
        {
            return await process.InvokeAsync(action, args, callbacks, ct).ConfigureAwait(false);
        }
        finally
        {
            if (process.ActiveCalls == 0) ScheduleIdleStop(plugin, process);
        }
    }

    private async Task<PluginProcess> GetOrStartAsync(PluginDescriptor plugin, InvokeCallbacks? callbacks, CancellationToken ct)
    {
        SemaphoreSlim gate;
        lock (_lock)
        {
            if (_running.TryGetValue(plugin.Id, out var existing) && !existing.HasExited) return existing;
            if (!_startLocks.TryGetValue(plugin.Id, out gate!)) _startLocks[plugin.Id] = gate = new SemaphoreSlim(1, 1);
        }

        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_lock)
                if (_running.TryGetValue(plugin.Id, out var existing) && !existing.HasExited) return existing;

            callbacks?.OnProgress?.Invoke(null, "正在启动插件…");
            var psi = launchers.CreateStartInfo(plugin, paths);
            var process = await PluginProcess.StartAsync(plugin, psi, paths, ct).ConfigureAwait(false);
            process.Exited += OnProcessExited;
            lock (_lock) _running[plugin.Id] = process;
            RunningChanged?.Invoke();
            return process;
        }
        finally
        {
            gate.Release();
        }
    }

    private void OnProcessExited(PluginProcess p)
    {
        bool removed;
        lock (_lock)
        {
            removed = _running.TryGetValue(p.Plugin.Id, out var cur) && ReferenceEquals(cur, p) && _running.Remove(p.Plugin.Id);
        }
        if (removed) RunningChanged?.Invoke();
    }

    private void ScheduleIdleStop(PluginDescriptor plugin, PluginProcess process)
    {
        var lifecycle = plugin.Manifest.Lifecycle;
        if (lifecycle.KeepAlive) return;

        var cts = new CancellationTokenSource();
        lock (_lock)
        {
            if (_idleTimers.Remove(plugin.Id, out var old)) old.Cancel();
            _idleTimers[plugin.Id] = cts;
        }

        _ = Task.Run(async () =>
        {
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, lifecycle.IdleTimeoutSec)), cts.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }

            lock (_lock)
            {
                if (process.ActiveCalls > 0) return;
                if (!(_running.TryGetValue(plugin.Id, out var cur) && ReferenceEquals(cur, process))) return;
                _running.Remove(plugin.Id);
                _idleTimers.Remove(plugin.Id);
            }
            await process.DisposeAsync().ConfigureAwait(false);
            RunningChanged?.Invoke();
        });
    }

    private void CancelIdleTimer(string pluginId)
    {
        lock (_lock)
            if (_idleTimers.Remove(pluginId, out var cts)) cts.Cancel();
    }

    /// <summary>立即停止所有插件进程。</summary>
    public async Task StopAllAsync()
    {
        PluginProcess[] all;
        lock (_lock)
        {
            all = _running.Values.ToArray();
            _running.Clear();
            foreach (var t in _idleTimers.Values) t.Cancel();
            _idleTimers.Clear();
        }
        await Task.WhenAll(all.Select(p => p.DisposeAsync().AsTask())).ConfigureAwait(false);
        RunningChanged?.Invoke();
    }

    public async ValueTask DisposeAsync() => await StopAllAsync().ConfigureAwait(false);
}
