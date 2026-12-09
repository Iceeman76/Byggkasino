namespace Byggkasino.Strategies;

public static class PlayerStrategies
{
    public static StrategyParameters Greedy { get; } = new(0.35, 0.2, 1, 0.8, 0, 0, 0.25, 1) { OpponentSweep = 0 };
    public static StrategyParameters Tactical { get; } = new(0.32, 0.24, 1.25, 0.9, 0.95, 1.15, 0.5, 1);
    private static readonly StrategyParameters Duel = new(0.33037762801153164, 0.3794905353362486, 0.7524643918676065, 0.45108601227688855, 1.1980135366913014, 0.7361485852700708, 0.39162054291636605, 3.9165665846416897);
    private static readonly StrategyParameters ThreePlayers = new(0.26480716763056195, 0.1267608653422802, 0.1717213088546995, 0.8047447042157759, 1.50673202961403, 1.206613889346615, 0.27056752575945914, 0.02953279681386775);
    private static readonly StrategyParameters FourPlayers = new(0.7084866459556698, 0.15494141712353776, 2.189699890397075, 0.24253113090324224, 1.9786162746716982, 1.5292091793811622, 0.3021259780260563, 1.5227216834459265);

    public static StrategyParameters OptimizedFor(int players) => players switch { 2 => Duel, 3 => ThreePlayers, 4 => FourPlayers, _ => throw new ArgumentOutOfRangeException(nameof(players)) };

    public static IPlayerStrategy Create(string name, int players, StrategyParameters? custom) => name switch
    {
        "Slump" => new RandomStrategy(),
        "Direkt" => new WeightedStrategy(Greedy),
        "Taktisk" => new WeightedStrategy(Tactical),
        "Tränad" when custom is not null => new WeightedStrategy(custom),
        _ => new WeightedStrategy(OptimizedFor(players))
    };
}
