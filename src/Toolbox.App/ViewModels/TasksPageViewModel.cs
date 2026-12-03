using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toolbox.Core;
using Toolbox.Core.Jobs;

namespace Toolbox.App.ViewModels;

public sealed partial class TasksPageViewModel : ViewModelBase
{
    private readonly ToolboxServices _services;

    public TasksPageViewModel(ToolboxServices services)
    {
        _services = services;
        Jobs.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    public ObservableCollection<Job> Jobs => _services.Jobs.Jobs;
    public bool IsEmpty => Jobs.Count == 0;

    [ObservableProperty] private Job? _selectedJob;

    [RelayCommand]
    private void ClearFinished() => _services.Jobs.ClearFinished();
}
