using System.Text.Json.Serialization;

namespace Hearth.Core.Health;

/// <summary>Source-generated JSON for the saved state (trim-safe on Android).</summary>
[JsonSourceGenerationOptions(UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(HearthState))]
public sealed partial class HearthJson : JsonSerializerContext;
