using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Toolbox.App.ViewModels;
using Toolbox.App.Views;
using Toolbox.Core;

namespace Toolbox.App;

public partial class App : Application
{
    private ToolboxServices? _services;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // 在 UI 线程上创建，JobManager 会捕获 UI 同步上下文
            _services = new ToolboxServices();
            ApplyTheme(_services.Settings.Current.Theme);

            var vm = new MainWindowViewModel(_services);
            desktop.MainWindow = new MainWindow { DataContext = vm };
            desktop.ShutdownRequested += (_, _) =>
            {
                // 退出时结束所有插件进程
                _services.Host.StopAllAsync().Wait(TimeSpan.FromSeconds(3));
            };
        }
        base.OnFrameworkInitializationCompleted();
    }

    public static void ApplyTheme(string theme)
    {
        if (Current is null) return;
        Current.RequestedThemeVariant = theme switch
        {
            "light" => ThemeVariant.Light,
            "dark" => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}
