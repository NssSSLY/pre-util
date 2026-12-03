using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using Toolbox.Core.Plugins;

namespace Toolbox.Core.Jobs;

/// <summary>
/// 任务调度：创建、执行、取消、保留历史。
/// 在 UI 线程上创建时，所有状态变更都会投递回 UI 线程；无同步上下文（CLI）时直接执行。
/// </summary>
public sealed class JobManager(PluginHost host)
{
    private const int MaxHistory = 200;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private long _nextId;

    public ObservableCollection<Job> Jobs { get; } = [];

    public Job Start(PluginDescriptor plugin, ActionDef action, JsonObject args)
    {
        var job = new Job(plugin, action, args) { Id = Interlocked.Increment(ref _nextId) };
        Post(() =>
        {
            Jobs.Insert(0, job);
            while (Jobs.Count > MaxHistory) Jobs.RemoveAt(Jobs.Count - 1);
        });
        _ = RunAsync(job);
        return job;
    }

    public void ClearFinished()
    {
        foreach (var j in Jobs.Where(j => j.IsFinished).ToList()) Jobs.Remove(j);
    }

    private async Task RunAsync(Job job)
    {
        Post(() => job.Status = JobStatus.Running);
        var callbacks = new InvokeCallbacks
        {
            OnProgress = (p, m) => Post(() => { job.Progress = p; if (m is not null) job.Message = m; }),
            OnLog = (level, text) => Post(() => job.AddLog(level, text)),
        };

        try
        {
            // 参数对象可能被 UI 继续引用，复制一份再交给插件
            var args = (JsonObject)job.Args.DeepClone();
            var result = await host.InvokeAsync(job.Plugin, job.Action.Id, args, callbacks, job.Token).ConfigureAwait(false);
            Post(() =>
            {
                job.Result = result;
                job.Progress = 100;
                job.Message = "完成";
                job.Finish(JobStatus.Succeeded);
            });
        }
        catch (OperationCanceledException)
        {
            Post(() => { job.Message = "已取消"; job.Finish(JobStatus.Canceled); });
        }
        catch (Exception ex)
        {
            Post(() =>
            {
                job.Error = ex.Message;
                job.Message = "失败";
                job.Finish(JobStatus.Failed);
            });
        }
    }

    private void Post(Action action)
    {
        if (_context is null || SynchronizationContext.Current == _context) action();
        else _context.Post(static s => ((Action)s!)(), action);
    }
}
