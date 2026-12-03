using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toolbox.App.ViewModels.Fields;
using Toolbox.Core;
using Toolbox.Core.Jobs;
using Toolbox.Core.Plugins;

namespace Toolbox.App.ViewModels;

public sealed partial class ToolPageViewModel : ViewModelBase
{
    private readonly ToolboxServices _services;
    private readonly Action _goBack;
    private readonly Dictionary<string, IReadOnlyList<FieldViewModel>> _fieldCache = new(StringComparer.OrdinalIgnoreCase);

    public ToolPageViewModel(PluginDescriptor plugin, ToolboxServices services, Action goBack)
    {
        Plugin = plugin;
        _services = services;
        _goBack = goBack;
        Actions = plugin.Manifest.Actions;
        _selectedAction = Actions.FirstOrDefault();
        RebuildFields();
    }

    public PluginDescriptor Plugin { get; }
    public string Name => Plugin.Manifest.Name;
    public string Description => Plugin.Manifest.Description ?? "";
    public string Icon => string.IsNullOrWhiteSpace(Plugin.Manifest.Icon) ? Name[..1] : Plugin.Manifest.Icon!;
    public string RuntimeLabel => Shell.RuntimeLabel(Plugin.Manifest.Runtime);
    public string Version => $"v{Plugin.Manifest.Version}";
    public string Category => Plugin.Manifest.Category;
    public IReadOnlyList<ActionDef> Actions { get; }
    public bool HasMultipleActions => Actions.Count > 1;

    public ObservableCollection<FieldViewModel> Fields { get; } = [];
    public bool HasFields => Fields.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionDescription), nameof(HasActionDescription))]
    private ActionDef? _selectedAction;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(CanRun), nameof(HasJob))]
    private Job? _currentJob;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private ResultViewModel? _result;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public string? ActionDescription => SelectedAction?.Description;
    public bool HasActionDescription => !string.IsNullOrWhiteSpace(ActionDescription);
    public bool IsRunning => CurrentJob?.IsRunning == true;
    public bool CanRun => SelectedAction is not null && !IsRunning;
    public bool HasJob => CurrentJob is not null;
    public bool HasResult => Result is not null;
    public bool HasError => !string.IsNullOrEmpty(Error);

    partial void OnSelectedActionChanged(ActionDef? value)
    {
        RebuildFields();
        RunCommand.NotifyCanExecuteChanged();
    }

    partial void OnCurrentJobChanged(Job? oldValue, Job? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= OnJobPropertyChanged;
        if (newValue is not null) newValue.PropertyChanged += OnJobPropertyChanged;
        RunCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void Back() => _goBack();

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Run()
    {
        if (SelectedAction is null) return;
        Error = null;
        Result = null;

        var valid = true;
        foreach (var f in Fields)
            if (!f.Validate()) valid = false;
        if (!valid) return;

        var args = new JsonObject();
        foreach (var f in Fields)
        {
            var v = f.GetValue();
            if (v is not null) args[f.Name] = v;
        }

        CurrentJob = _services.Jobs.Start(Plugin, SelectedAction, args);
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel() => CurrentJob?.Cancel();

    private void RebuildFields()
    {
        Fields.Clear();
        if (SelectedAction is null) return;

        if (!_fieldCache.TryGetValue(SelectedAction.Id, out var list))
        {
            list = SelectedAction.Inputs.Select(FieldViewModel.Create).ToList();
            _fieldCache[SelectedAction.Id] = list;
        }
        foreach (var f in list) Fields.Add(f);
        OnPropertyChanged(nameof(HasFields));
    }

    private void OnJobPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not Job job || !ReferenceEquals(job, CurrentJob)) return;
        if (e.PropertyName == nameof(Job.Status))
        {
            OnPropertyChanged(nameof(IsRunning));
            OnPropertyChanged(nameof(CanRun));
            RunCommand.NotifyCanExecuteChanged();
            CancelCommand.NotifyCanExecuteChanged();

            if (job.IsSucceeded) Result = ResultViewModel.From(job.Result);
            else if (job.IsFailed) Error = job.Error;
        }
    }
}
