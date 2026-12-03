using System.Collections.ObjectModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using Toolbox.Protocol;

namespace Toolbox.App.ViewModels;

/// <summary>把插件返回的 {"type","value"} 转换为可显示的结果。</summary>
public sealed class ResultViewModel : ViewModelBase
{
    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private ResultViewModel(string kind) => Kind = kind;

    public string Kind { get; }
    public string? Text { get; private init; }
    public bool IsMonospace { get; private init; }
    public ObservableCollection<FileItemViewModel> Files { get; } = [];
    public Bitmap? Image { get; private init; }
    public string? ImagePath { get; private init; }

    public bool IsText => Text is not null;
    public bool IsFiles => Files.Count > 0;
    public bool IsImage => Image is not null;

    public static ResultViewModel From(JsonNode? node)
    {
        if (node is JsonObject o && o["type"] is JsonValue tv && tv.TryGetValue<string>(out var type))
        {
            var value = o["value"];
            switch (type)
            {
                case ResultTypes.Text:
                case ResultTypes.Markdown:
                    return new ResultViewModel(type) { Text = value?.ToString() ?? "" };

                case ResultTypes.Files:
                {
                    var r = new ResultViewModel(type);
                    var list = value is JsonArray arr ? arr.Select(x => x?.ToString()) : [value?.ToString()];
                    foreach (var p in list.Where(p => !string.IsNullOrEmpty(p))) r.Files.Add(new FileItemViewModel(p!));
                    return r;
                }

                case ResultTypes.Image:
                {
                    var path = value?.ToString();
                    try
                    {
                        if (path is not null && File.Exists(path))
                            return new ResultViewModel(type) { Image = new Bitmap(path), ImagePath = path };
                    }
                    catch { /* 不支持的格式，回退为文本 */ }
                    return new ResultViewModel(ResultTypes.Text) { Text = path ?? "" };
                }

                case ResultTypes.Json:
                    return new ResultViewModel(type) { Text = value?.ToJsonString(Pretty) ?? "null", IsMonospace = true };
            }
        }
        return new ResultViewModel(ResultTypes.Json) { Text = node?.ToJsonString(Pretty) ?? "（无返回值）", IsMonospace = true };
    }
}

public sealed class FileItemViewModel
{
    public FileItemViewModel(string path)
    {
        Path = path;
        OpenCommand = new RelayCommand(() => Shell.Open(Path));
        RevealCommand = new RelayCommand(() => Shell.Reveal(Path));
    }

    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string? Folder => System.IO.Path.GetDirectoryName(Path);
    public IRelayCommand OpenCommand { get; }
    public IRelayCommand RevealCommand { get; }

    public string SizeText
    {
        get
        {
            try
            {
                var len = new FileInfo(Path).Length;
                string[] units = ["B", "KB", "MB", "GB"];
                double v = len; var i = 0;
                while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
                return $"{v:0.#} {units[i]}";
            }
            catch { return ""; }
        }
    }
}
