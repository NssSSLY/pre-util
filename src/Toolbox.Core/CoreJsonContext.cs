using System.Text.Json;
using System.Text.Json.Serialization;
using Toolbox.Core.Plugins;
using Toolbox.Core.Settings;

namespace Toolbox.Core;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PluginManifest))]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class CoreJsonContext : JsonSerializerContext;
