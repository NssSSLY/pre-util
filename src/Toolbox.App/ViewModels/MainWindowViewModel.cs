using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toolbox.Core;
using Toolbox.Core.Jobs;
using Toolbox.Core.Plugins;

namespace Toolbox.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly ToolboxServices _services;
    private readonly Dictionary<string, ToolPageViewModel> _toolPages = new(StringComparer.OrdinalIgnoreCase);

    public MainWindowViewModel(ToolboxServices services)
    {
        _services = services;
        Home = new HomePageViewModel(services, OpenTool);
        Tasks = new TasksPageViewModel(services);
        Settings = new SettingsPageViewModel(services);

        NavItems =
        [
            new NavItem("home", "全部工具", "\uE80F"),
            new NavItem("tasks", "任务中心", "\uE9D5"),
        ];
        _selectedNav = NavItems[0];
        _currentPage = Home;

        services.Jobs.Jobs.CollectionChanged += OnJobsChanged;
    }

    public HomePageViewModel Home { get; }
    public TasksPageViewModel Tasks { get; }
    public SettingsPageViewModel Settings { get; }
    public ObservableCollection<NavItem> NavItems { get; }

    [ObservableProperty] private NavItem? _selectedNav;
    [ObservableProperty] private ViewModelBase _currentPage;
    [ObservableProperty] private int _runningJobs;

    public bool IsSettingsActive => CurrentPage is SettingsPageViewModel;
    public bool HasRunningJobs => RunningJobs > 0;

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (value is null) return;
        CurrentPage = value.Key switch
        {
            "tasks" => Tasks,
            _ => Home,
        };
    }

    partial void OnCurrentPageChanged(ViewModelBase value) => OnPropertyChanged(nameof(IsSettingsActive));
    partial void OnRunningJobsChanged(int value) => OnPropertyChanged(nameof(HasRunningJobs));

    [RelayCommand]
    private void OpenSettings()
    {
        SelectedNav = null;
        CurrentPage = Settings;
    }

    private void OpenTool(PluginDescriptor plugin)
    {
        if (!_toolPages.TryGetValue(plugin.Id, out var page))
            _toolPages[plugin.Id] = page = new ToolPageViewModel(plugin, _services, GoHome);
        CurrentPage = page;
    }

    private void GoHome()
    {
        if (SelectedNav?.Key != "home") SelectedNav = NavItems[0];
        CurrentPage = Home;
    }

    private void OnJobsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (Job j in e.NewItems ?? Array.Empty<Job>()) j.PropertyChanged += OnJobPropertyChanged;
        foreach (Job j in e.OldItems ?? Array.Empty<Job>()) j.PropertyChanged -= OnJobPropertyChanged;
        UpdateRunning();
    }

    private void OnJobPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Job.Status)) UpdateRunning();
    }

    private void UpdateRunning() => RunningJobs = _services.Jobs.Jobs.Count(j => j.IsRunning);
}
