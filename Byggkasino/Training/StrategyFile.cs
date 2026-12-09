using System.Text.Json;
using System.Text.Json.Serialization;
using Byggkasino.Strategies;

namespace Byggkasino.Training;

public static class StrategyFile
{
    public static string Write(StrategyParameters parameters) => JsonSerializer.Serialize(parameters, StrategyJsonContext.Default.StrategyParameters);

    public static StrategyParameters Read(string json) => JsonSerializer.Deserialize(json, StrategyJsonContext.Default.StrategyParameters) is { IsValid: true } parameters
        ? parameters
        : throw new FormatException("Invalid strategy parameters.");
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(StrategyParameters))]
internal sealed partial class StrategyJsonContext : JsonSerializerContext;
