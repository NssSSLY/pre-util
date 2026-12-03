using System.Text.Json;
using System.Text.Json.Nodes;

namespace Toolbox.Protocol;

/// <summary>结果对象构造器：{"type": "...", "value": ...}</summary>
public static class Results
{
    public static JsonObject Text(string text) => Make(ResultTypes.Text, text);
    public static JsonObject Markdown(string markdown) => Make(ResultTypes.Markdown, markdown);
    public static JsonObject Image(string path) => Make(ResultTypes.Image, path);
    public static JsonObject Json(JsonNode? value) => Make(ResultTypes.Json, value);

    public static JsonObject Files(params IEnumerable<string> paths)
    {
        var arr = new JsonArray();
        foreach (var p in paths) arr.Add((JsonNode)JsonValue.Create(p));
        return Make(ResultTypes.Files, arr);
    }

    private static JsonObject Make(string type, JsonNode? value) => new() { ["type"] = type, ["value"] = value };
}

/// <summary>读取调用参数的便捷扩展。</summary>
public static class ArgsExtensions
{
    public static string? GetString(this JsonObject args, string name)
        => args.TryGetPropertyValue(name, out var n) && n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n?.ToString();

    public static string GetString(this JsonObject args, string name, string fallback)
        => args.GetString(name) is { Length: > 0 } s ? s : fallback;

    public static IReadOnlyList<string> GetStrings(this JsonObject args, string name)
    {
        if (!args.TryGetPropertyValue(name, out var n) || n is null) return [];
        if (n is JsonArray arr) return arr.Where(x => x is not null).Select(x => x!.GetValue<string>()).ToList();
        return [n.ToString()];
    }

    public static bool GetBool(this JsonObject args, string name, bool fallback = false)
        => args.TryGetPropertyValue(name, out var n) && n is JsonValue v
            ? v.GetValueKind() switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => bool.TryParse(v.GetValue<string>(), out var b) ? b : fallback,
                _ => fallback
            }
            : fallback;

    public static double GetNumber(this JsonObject args, string name, double fallback = 0)
        => args.TryGetPropertyValue(name, out var n) && n is JsonValue v
            ? v.GetValueKind() switch
            {
                JsonValueKind.Number => v.GetValue<double>(),
                JsonValueKind.String => double.TryParse(v.GetValue<string>(), out var d) ? d : fallback,
                _ => fallback
            }
            : fallback;
}
