using System.Text.Json.Serialization;

namespace Byggkasino.Strategies;

public sealed record StrategyParameters([property: JsonRequired] double Card, [property: JsonRequired] double Spade, [property: JsonRequired] double Special, [property: JsonRequired] double Sweep, [property: JsonRequired] double Build, [property: JsonRequired] double Risk, [property: JsonRequired] double Retain, [property: JsonRequired] double Endgame)
{
    private const double DefaultOpponentSweep = 8;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    public double OpponentSweep { get; init; } = DefaultOpponentSweep;

    public double[] Values() => [Card, Spade, Special, Sweep, Build, Risk, Retain, Endgame, OpponentSweep];

    public static StrategyParameters FromValues(IReadOnlyList<double> values) =>
        new(values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7]) { OpponentSweep = values.Count > 8 ? values[8] : DefaultOpponentSweep };

    [JsonIgnore]
    public bool IsValid => Values().All(value => double.IsFinite(value) && value is >= 0 and <= 12);
}
