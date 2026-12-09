namespace Byggkasino.Strategies;

public sealed class RandomStrategy : IPlayerStrategy
{
    public Move ChooseMove(StrategyContext context, Random random) => context.LegalMoves[random.Next(context.LegalMoves.Count)];
}
