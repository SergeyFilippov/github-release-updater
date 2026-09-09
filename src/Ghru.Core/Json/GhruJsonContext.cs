using System.Text.Json.Serialization;
using Ghru.Core.Configuration;
using Ghru.Core.State;

namespace Ghru.Core.Json;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(RootConfig))]
[JsonSerializable(typeof(RootState))]
internal partial class GhruJsonContext : JsonSerializerContext
{
}
