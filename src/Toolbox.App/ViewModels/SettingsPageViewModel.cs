using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toolbox.Core;

namespace Toolbox.App.ViewModels;

public sealed partial class SettingsPageViewModel : ViewModelBase
{
    private readonly ToolboxServices _services;

    public SettingsPageViewModel(ToolboxServices services)
    {
        _services = services;
        _selectedThemeIndex = services.Settings.Current.Theme switch
        {
            "light" => 1,
            "dark" => 2,
            _ => 0,
        };
        _useMica = services.Settings.Current.UseMica;
        _runningPlugins = services.Host.RunningCount;
        services.Host.RunningChanged += () =>
            Dispatcher.UIThread.Post(() => RunningPlugins = services.Host.RunningCount);
    }

    public IReadOnlyList<string> ThemeOptions { get; } = ["跟随系统", "浅色", "深色"];
    public string UserPluginsDir => _services.Paths.UserPluginsDir;
    public string DataRoot => _services.Paths.DataRoot;
    public IReadOnlyList<string> PluginSearchDirs => _services.Paths.PluginSearchDirs;

    [ObservableProperty] private int _selectedThemeIndex;
    [ObservableProperty] private bool _useMica;
    [ObservableProperty] private int _runningPlugins;

    partial void OnSelectedThemeIndexChanged(int value)
    {
        var theme = value switch { 1 => "light", 2 => "dark", _ => "system" };
        _services.Settings.Current.Theme = theme;
        _services.Settings.Save();
        App.ApplyTheme(theme);
    }

    partial void OnUseMicaChanged(bool value)
    {
        _services.Settings.Current.UseMica = value;
        _services.Settings.Save();
    }

    [RelayCommand]
    private void OpenPluginsFolder() => Shell.Reveal(UserPluginsDir);

    [RelayCommand]
    private void OpenDataFolder() => Shell.Reveal(DataRoot);

    [RelayCommand]
    private async Task StopAllPluginsAsync() => await _services.Host.StopAllAsync();
}
