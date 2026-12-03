using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toolbox.Core;
using Toolbox.Core.Plugins;

namespace Toolbox.App.ViewModels;

public sealed partial class HomePageViewModel : ViewModelBase
{
    public const string AllCategory = "全部";

    private readonly ToolboxServices _services;
    private readonly Action<PluginDescriptor> _open;
    private List<ToolItemViewModel> _all = [];

    public HomePageViewModel(ToolboxServices services, Action<PluginDescriptor> open)
    {
        _services = services;
        _open = open;
        _selectedCategory = AllCategory;
        Load();
    }

    public ObservableCollection<ToolItemViewModel> Tools { get; } = [];
    public ObservableCollection<string> Categories { get; } = [];

    [ObservableProperty] private string? _selectedCategory;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string? _errorSummary;
    [ObservableProperty] private string _subtitle = "";

    public bool HasErrors => !string.IsNullOrEmpty(ErrorSummary);
    public bool IsEmpty => Tools.Count == 0;

    partial void OnSelectedCategoryChanged(string? value) => ApplyFilter();
    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnErrorSummaryChanged(string? value) => OnPropertyChanged(nameof(HasErrors));

    [RelayCommand]
    private void Reload()
    {
        _services.Registry.Reload();
        Load();
    }

    [RelayCommand]
    private void OpenPluginsFolder() => Shell.Reveal(_services.Paths.UserPluginsDir);

    private void Load()
    {
        var registry = _services.Registry;
        _all = registry.Plugins.Select(p => new ToolItemViewModel(p, _open)).ToList();

        var current = SelectedCategory;
        Categories.Clear();
        Categories.Add(AllCategory);
        foreach (var c in _all.Select(t => t.Category).Distinct()) Categories.Add(c);
        SelectedCategory = current is not null && Categories.Contains(current) ? current : AllCategory;

        ErrorSummary = registry.Errors.Count == 0
            ? null
            : $"有 {registry.Errors.Count} 个插件加载失败：" + string.Join("；", registry.Errors.Select(e => $"{Path.GetFileName(Path.GetDirectoryName(e.Path))}（{e.Message}）"));
        Subtitle = $"共 {_all.Count} 个工具 · 插件目录：{_services.Paths.UserPluginsDir}";
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = SearchText?.Trim() ?? "";
        var cat = SelectedCategory;
        var filtered = _all.Where(t =>
            (cat is null || cat == AllCategory || t.Category == cat) &&
            (q.Length == 0 || t.Matches(q)));

        Tools.Clear();
        foreach (var t in filtered) Tools.Add(t);
        OnPropertyChanged(nameof(IsEmpty));
    }
}

public sealed class ToolItemViewModel
{
    public ToolItemViewModel(PluginDescriptor plugin, Action<PluginDescriptor> open)
    {
        Plugin = plugin;
        OpenCommand = new RelayCommand(() => open(plugin));
    }

    public PluginDescriptor Plugin { get; }
    public string Name => Plugin.Manifest.Name;
    public string Description => Plugin.Manifest.Description ?? "";
    public string Category => Plugin.Manifest.Category;
    public string Icon => string.IsNullOrWhiteSpace(Plugin.Manifest.Icon) ? Name[..1] : Plugin.Manifest.Icon!;
    public string RuntimeLabel => Shell.RuntimeLabel(Plugin.Manifest.Runtime);
    public string ActionsText => Plugin.Manifest.Actions.Count > 1 ? $"{Plugin.Manifest.Actions.Count} 个功能" : Plugin.Manifest.Actions[0].Title;
    public IRelayCommand OpenCommand { get; }

    public bool Matches(string q) =>
        Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
        Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
        Plugin.Id.Contains(q, StringComparison.OrdinalIgnoreCase) ||
        Plugin.Manifest.Actions.Any(a => a.Title.Contains(q, StringComparison.OrdinalIgnoreCase));
}
