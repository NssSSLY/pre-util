using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toolbox.Core.Plugins;

namespace Toolbox.Core.Jobs;

public enum JobStatus { Queued, Running, Succeeded, Failed, Canceled }

/// <summary>一次工具调用。属性变更总是在创建 JobManager 的同步上下文（UI 线程）上触发。</summary>
public sealed partial class Job : ObservableObject
{
    private const int MaxLogLines = 500;
    private readonly CancellationTokenSource _cts = new();
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Job(PluginDescriptor plugin, ActionDef action, JsonObject args)
    {
        Plugin = plugin;
        Action = action;
        Args = args;
        CancelCommand = new RelayCommand(Cancel, () => !IsFinished);
    }

    public long Id { get; init; }
    public PluginDescriptor Plugin { get; }
    public ActionDef Action { get; }
    public JsonObject Args { get; }
    public DateTime CreatedAt { get; } = DateTime.Now;
    public string Title => $"{Plugin.Manifest.Name} · {Action.Title}";
    public string? Icon => Plugin.Manifest.Icon;
    public string CreatedAtText => CreatedAt.ToString("HH:mm:ss");
    public ObservableCollection<string> Logs { get; } = [];
    public RelayCommand CancelCommand { get; }
    public Task Completion => _completion.Task;
    internal CancellationToken Token => _cts.Token;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsRunning), nameof(IsFinished), nameof(IsFailed), nameof(IsSucceeded))]
    public partial JobStatus Status { get; set; } // 默认 Queued

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProgress), nameof(ProgressValue))]
    public partial double? Progress { get; set; }

    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial JsonNode? Result { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial TimeSpan? Duration { get; set; }

    public bool HasProgress => Progress is not null;
    public double ProgressValue => Progress ?? 0;
    public bool IsRunning => Status is JobStatus.Running or JobStatus.Queued;
    public bool IsFinished => !IsRunning;
    public bool IsFailed => Status == JobStatus.Failed;
    public bool IsSucceeded => Status == JobStatus.Succeeded;

    public string StatusText => Status switch
    {
        JobStatus.Queued => "排队中",
        JobStatus.Running => "运行中",
        JobStatus.Succeeded => "已完成",
        JobStatus.Failed => "失败",
        JobStatus.Canceled => "已取消",
        _ => Status.ToString()
    };

    public void Cancel()
    {
        if (!IsFinished) _cts.Cancel();
    }

    internal void AddLog(string level, string text)
    {
        Logs.Add(level is "info" or "stdout" ? text : $"[{level}] {text}");
        while (Logs.Count > MaxLogLines) Logs.RemoveAt(0);
    }

    internal void Finish(JobStatus status)
    {
        Status = status;
        Duration = DateTime.Now - CreatedAt;
        CancelCommand.NotifyCanExecuteChanged();
        _completion.TrySetResult();
    }
}
