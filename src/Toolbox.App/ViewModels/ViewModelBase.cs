using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Toolbox.App.ViewModels;

public abstract class ViewModelBase : ObservableObject;

public sealed class NavItem(string key, string title, string glyph)
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
}

internal static class Shell
{
    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { /* 忽略：无关联程序等 */ }
    }

    public static void Reveal(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Process.Start("explorer.exe", $"\"{path}\"");
        }
        catch { }
    }

    public static string RuntimeLabel(string runtime) => runtime switch
    {
        "csharp" => "C#",
        "python" => "Python",
        "lua" => "Lua",
        "exe" => "EXE",
        _ => runtime
    };
}
