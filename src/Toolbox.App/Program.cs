using Avalonia;
using Avalonia.Media;
using Toolbox.App.Cli;

namespace Toolbox.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // 命令行模式：不初始化任何 UI，速度快、内存小
        if (args.Length > 0 && CliRunner.IsCliCommand(args[0]))
            return CliRunner.Run(args);

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia 设计器也会调用此方法
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new FontManagerOptions { DefaultFamilyName = "Microsoft YaHei UI" })
            .LogToTrace();
}
