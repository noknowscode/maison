using System.Text.Json.Serialization;

namespace Maison.Core.Health;

/// <summary>Source-generated JSON for the saved state (trim-safe on Android).</summary>
[JsonSourceGenerationOptions(UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(MaisonState))]
public sealed partial class MaisonJson : JsonSerializerContext;
