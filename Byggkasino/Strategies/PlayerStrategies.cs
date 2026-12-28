namespace Byggkasino.Strategies;

public static class PlayerStrategies
{
    public const string Grandmaster = "Stormästare";
    public const string Master = "Mästare";
    public const string Beginner = "Nybörjare";
    public const string Cheater = "Fuskare";
    public const string Trained = "Tränad";

    public static IReadOnlyList<string> BuiltInNames { get; } = Array.AsReadOnly(new[] { Grandmaster, Master, Beginner, Cheater });

    public static StrategyParameters Greedy { get; } = new(0.35, 0.2, 1, 0.8, 0, 0, 0.25, 1) { OpponentSweep = 1 };
    public static StrategyParameters Tactical { get; } = new(0.32, 0.24, 1.25, 0.9, 0.95, 1.15, 0.5, 1);
    private static readonly StrategyParameters Duel = new(0.3371855514909217, 0.2639666903601131, 0.5549376755714236, 0.41535585540582515, 1.154986204971549, 0.8571624899225265, 0.5417497712527951, 7.242997874786702) { OpponentSweep = 2.6816822159235794 };
    private static readonly StrategyParameters ThreePlayers = new(0.2979886292662832, 0.3745639613313156, 1.1318224860165083, 0.9783361066462789, 1.0046529717204453, 1.1595767789865858, 0.8779452386358797, 0.062361859143078346) { OpponentSweep = 1.9013220123655659 };
    private static readonly StrategyParameters FourPlayers = new(0.4506234445724754, 0.13839902498101947, 0.8853917412973754, 0.09394258341238954, 2.275210195893851, 2.025348009342732, 0.8353458706262011, 0.7657082851448123) { OpponentSweep = 2 };

    public static StrategyParameters OptimizedFor(int players) => players switch { 2 => Duel, 3 => ThreePlayers, 4 => FourPlayers, _ => throw new ArgumentOutOfRangeException(nameof(players)) };

    public static string DisplayName(string strategy, string? customName) => strategy is Trained && customName?.Trim() is { Length: > 0 } name ? name : strategy;

    public static WeightedStrategy CreateHandReading(int players) => new(OptimizedFor(players)) { CanSeeOpponentHands = true };

    public static IPlayerStrategy Create(string name, int players, StrategyParameters? custom) => name switch
    {
        Beginner or "Direkt" => new WeightedStrategy(Greedy),
        Master or "Taktisk" => new WeightedStrategy(Tactical),
        Cheater => new CheaterStrategy(players),
        Trained when custom is not null => new WeightedStrategy(custom),
        _ => new WeightedStrategy(OptimizedFor(players))
    };
}
