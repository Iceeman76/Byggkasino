namespace Byggkasino.Strategies;

public interface IPlayerStrategy
{
    Move ChooseMove(StrategyContext context, Random random);
}

public sealed record StrategyContext(IReadOnlyList<TableEntry> Table, IReadOnlyList<Move> LegalMoves, IReadOnlyList<Card> UnseenCards, int OpponentHandSize, bool LastTurn, bool SideHadLastCapture)
{
    public int? CurrentPlayer { get; init; }
    public int? NextPlayer { get; init; }
    public int? NextPlayerHandSize { get; init; }
    public IReadOnlyList<int> KnownCoverValues { get; init; } = [];
    internal (int Opponents, int NextPlayer)? RevealedHandValues { get; init; }
}
