using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toolbox.Core.Plugins;

namespace Toolbox.App.ViewModels.Fields;

/// <summary>动态表单中的一个字段。根据 InputDef.type 创建对应子类，由 DataTemplate 渲染。</summary>
public abstract partial class FieldViewModel(InputDef def) : ViewModelBase
{
    public InputDef Def { get; } = def;
    public string Name => Def.Name;
    public string Label => (Def.Label ?? Def.Name) + (Def.Required ? " *" : "");
    public string? Description => Def.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Def.Description);
    public string? Placeholder => Def.Placeholder;

    [ObservableProperty] private string? _error;

    public abstract JsonNode? GetValue();
    protected abstract bool IsEmpty { get; }

    public bool Validate()
    {
        Error = Def.Required && IsEmpty ? "此项为必填" : null;
        return Error is null;
    }

    public static FieldViewModel Create(InputDef def) => def.Type switch
    {
        InputTypes.Multiline => new TextFieldViewModel(def, multiline: true),
        InputTypes.Number => new NumberFieldViewModel(def),
        InputTypes.Bool => new BoolFieldViewModel(def),
        InputTypes.Select => new SelectFieldViewModel(def),
        InputTypes.File => new PathFieldViewModel(def, isFolder: false),
        InputTypes.Folder => new PathFieldViewModel(def, isFolder: true),
        _ => new TextFieldViewModel(def, multiline: false),
    };

    protected static string? DefaultString(InputDef def)
        => def.Default is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : def.Default?.ToString();
}

public sealed partial class TextFieldViewModel : FieldViewModel
{
    public TextFieldViewModel(InputDef def, bool multiline) : base(def)
    {
        IsMultiline = multiline;
        _text = DefaultString(def) ?? "";
    }

    public bool IsMultiline { get; }
    public TextWrapping Wrapping => IsMultiline ? TextWrapping.Wrap : TextWrapping.NoWrap;
    public double InputMinHeight => IsMultiline ? 96 : 32;
    [ObservableProperty] private string _text;

    protected override bool IsEmpty => string.IsNullOrEmpty(Text);
    public override JsonNode? GetValue() => Text;
}

public sealed partial class NumberFieldViewModel : FieldViewModel
{
    public NumberFieldViewModel(InputDef def) : base(def)
    {
        if (def.Default is JsonValue v && v.GetValueKind() == JsonValueKind.Number) _value = v.GetValue<decimal>();
        else if (decimal.TryParse(DefaultString(def), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) _value = d;
    }

    [ObservableProperty] private decimal? _value;
    public decimal Minimum => Def.Min is { } m ? (decimal)m : decimal.MinValue;
    public decimal Maximum => Def.Max is { } m ? (decimal)m : decimal.MaxValue;
    public decimal Increment => Def.Step is { } s ? (decimal)s : 1;

    protected override bool IsEmpty => Value is null;
    public override JsonNode? GetValue() => Value is { } v ? JsonValue.Create((double)v) : null;
}

public sealed partial class BoolFieldViewModel : FieldViewModel
{
    public BoolFieldViewModel(InputDef def) : base(def)
    {
        _isChecked = def.Default is JsonValue v && v.GetValueKind() == JsonValueKind.True;
    }

    [ObservableProperty] private bool _isChecked;
    protected override bool IsEmpty => false;
    public override JsonNode? GetValue() => IsChecked;
}

public sealed partial class SelectFieldViewModel : FieldViewModel
{
    public SelectFieldViewModel(InputDef def) : base(def)
    {
        Options = def.Options ?? [];
        var d = DefaultString(def);
        _selected = d is not null && Options.Contains(d) ? d : Options.FirstOrDefault();
    }

    public IReadOnlyList<string> Options { get; }
    [ObservableProperty] private string? _selected;
    protected override bool IsEmpty => Selected is null;
    public override JsonNode? GetValue() => Selected;
}

/// <summary>文件 / 文件夹选择，支持多选与拖放。</summary>
public sealed partial class PathFieldViewModel : FieldViewModel
{
    public PathFieldViewModel(InputDef def, bool isFolder) : base(def)
    {
        IsFolder = isFolder;
        Paths.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasPaths));
            OnPropertyChanged(nameof(Hint));
        };
        if (DefaultString(def) is { Length: > 0 } d) Add(d);
    }

    public bool IsFolder { get; }
    public bool Multiple => Def.Multiple;
    public IReadOnlyList<string> Accept => Def.Accept ?? [];
    public ObservableCollection<PathItem> Paths { get; } = [];
    public bool HasPaths => Paths.Count > 0;
    public string BrowseText => IsFolder ? "选择文件夹" : "选择文件";
    public string Glyph => IsFolder ? "\uE8B7" : "\uE8E5";

    public string Hint
    {
        get
        {
            var what = IsFolder ? "文件夹" : "文件";
            var accept = Accept.Count > 0 ? $"（{string.Join(" ", Accept)}）" : "";
            return HasPaths && !Multiple ? $"拖入新的{what}可替换" : $"拖拽{what}到这里{accept}";
        }
    }

    public bool IsAccepted(string path)
    {
        if (IsFolder) return Directory.Exists(path);
        if (!File.Exists(path)) return false;
        if (Accept.Count == 0) return true;
        var ext = Path.GetExtension(path);
        return Accept.Any(a => a == "*" || string.Equals(a, ext, StringComparison.OrdinalIgnoreCase));
    }

    public void AddRange(IEnumerable<string> paths)
    {
        foreach (var p in paths.Where(IsAccepted))
        {
            if (!Multiple) Paths.Clear();
            Add(p);
            if (!Multiple) break;
        }
        Validate();
    }

    private void Add(string path)
    {
        if (Paths.Any(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase))) return;
        PathItem? item = null;
        item = new PathItem(path, new RelayCommand(() => Paths.Remove(item!)));
        Paths.Add(item);
    }

    [RelayCommand]
    private void Clear() => Paths.Clear();

    protected override bool IsEmpty => Paths.Count == 0;

    public override JsonNode? GetValue()
    {
        if (Multiple) return new JsonArray(Paths.Select(p => (JsonNode)p.Path).ToArray());
        return Paths.Count > 0 ? Paths[0].Path : null;
    }
}

public sealed class PathItem(string path, IRelayCommand remove)
{
    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : Path;
    public string? Folder => System.IO.Path.GetDirectoryName(Path);
    public IRelayCommand RemoveCommand { get; } = remove;
}
