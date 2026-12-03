using Toolbox.Core.Jobs;
using Toolbox.Core.Plugins;
using Toolbox.Core.Settings;

namespace Toolbox.Core;

/// <summary>组合根：手动装配所有服务（零反射，AOT 友好）。</summary>
public sealed class ToolboxServices : IAsyncDisposable
{
    public AppPaths Paths { get; }
    public SettingsStore Settings { get; }
    public PluginRegistry Registry { get; }
    public PluginHost Host { get; }
    public JobManager Jobs { get; }

    public ToolboxServices(AppPaths? paths = null)
    {
        Paths = paths ?? new AppPaths();
        Settings = new SettingsStore(Paths);
        Settings.Load();
        Registry = new PluginRegistry(Paths);
        Registry.Reload();
        Host = new PluginHost(Paths, RuntimeLauncherSet.CreateDefault());
        Jobs = new JobManager(Host);
    }

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
