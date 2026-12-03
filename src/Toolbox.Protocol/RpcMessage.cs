using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Toolbox.Protocol;

/// <summary>
/// 宿主与插件之间的单条消息（NDJSON：一行一个 JSON 对象）。
/// <list type="bullet">
/// <item>请求：id + method + params</item>
/// <item>通知：method + params（无 id）</item>
/// <item>响应：id + result 或 id + error</item>
/// </list>
/// </summary>
public sealed class RpcMessage
{
    [JsonPropertyName("id")] public long? Id { get; set; }
    [JsonPropertyName("method")] public string? Method { get; set; }
    [JsonPropertyName("params")] public JsonObject? Params { get; set; }
    [JsonPropertyName("result")] public JsonNode? Result { get; set; }
    [JsonPropertyName("error")] public RpcError? Error { get; set; }

    [JsonIgnore] public bool IsResponse => Method is null && Id is not null;
}

public sealed class RpcError
{
    [JsonPropertyName("code")] public string Code { get; set; } = RpcErrorCodes.Internal;
    [JsonPropertyName("message")] public string Message { get; set; } = "";
}

public static class RpcErrorCodes
{
    public const string Internal = "E_INTERNAL";
    public const string Input = "E_INPUT";
    public const string UnknownAction = "E_UNKNOWN_ACTION";
    public const string UnknownMethod = "E_UNKNOWN_METHOD";
    public const string Canceled = "E_CANCELED";
}

/// <summary>协议方法名与常量。</summary>
public static class RpcMethods
{
    public const int ProtocolVersion = 1;

    // 宿主 -> 插件
    public const string Initialize = "initialize";
    public const string Invoke = "invoke";
    public const string Cancel = "cancel";
    public const string Shutdown = "shutdown";

    // 插件 -> 宿主（通知）
    public const string Progress = "progress";
    public const string Log = "log";
}

/// <summary>插件返回结果的类型（result.type）。</summary>
public static class ResultTypes
{
    public const string Text = "text";
    public const string Markdown = "markdown";
    public const string Files = "files";
    public const string Image = "image";
    public const string Json = "json";
}

[JsonSourceGenerationOptions(
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(RpcMessage))]
public sealed partial class ProtocolJsonContext : JsonSerializerContext;
