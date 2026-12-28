using System.Numerics;

namespace Byggkasino.Strategies;

internal sealed class CheaterStrategy(int players) : IPlayerStrategy
{
    private readonly WeightedStrategy handReading = PlayerStrategies.CreateHandReading(players);

    public Move ChooseMove(StrategyContext context, Random random) => handReading.ChooseMove(context, random);

    internal Move ChooseMove(Game game, Random random)
    {
        var preferred = game.ChooseMove(handReading, random);
        var moves = game.SearchMoves.ToArray();

        if (moves.Length == 1)
        {
            return moves[0];
        }

        var depthLimit = 0;

        for (var player = 0; player < game.PlayerCount; player++)
        {
            depthLimit += game.Hand(player).Count;
        }

        var search = new PacketSearch(game.PlayerCount == 2 ? 6000 : 1100);

        for (var depth = 1; depth <= depthLimit; depth++)
        {
            var result = search.Evaluate(game, depth, double.NegativeInfinity, double.PositiveInfinity, preferred, moves);

            if (search.BudgetExhausted)
            {
                break;
            }

            preferred = result.Move;
        }

        return preferred;
    }

    private sealed class PacketSearch(int remainingNodes)
    {
        public bool BudgetExhausted => remainingNodes < 0;

        public (Move Move, PositionValue Value) Evaluate(Game game, int depth, double alpha, double beta, Move? preferred = null, IEnumerable<Move>? moves = null)
        {
            if (--remainingNodes < 0)
            {
                return default;
            }

            if (depth == 0 || game.PacketComplete)
            {
                return (default, PositionValue.FromGame(game));
            }

            var player = game.CurrentPlayer;
            var best = default((Move Move, PositionValue Value));
            var bestScore = double.NegativeInfinity;

            foreach (var move in (moves ?? game.SearchMoves).OrderByDescending(move => move == preferred ? double.PositiveInfinity : MovePriority(game.Table, move)))
            {
                var result = Evaluate(game.Explore(move), depth - 1, -beta, -alpha);

                if (BudgetExhausted)
                {
                    return default;
                }

                var score = result.Value.ForPlayer(player);

                if (score > bestScore)
                {
                    best = (move, result.Value);
                    bestScore = score;
                }

                if (game.PlayerCount == 2)
                {
                    alpha = Math.Max(alpha, bestScore);

                    if (alpha >= beta)
                    {
                        break;
                    }
                }
            }

            return best;
        }

        private static double MovePriority(IReadOnlyList<TableEntry> table, Move move)
        {
            if (move.Kind is not MoveKind.Capture)
            {
                return move.Kind is MoveKind.Build ? -1 : -2;
            }

            var count = BitOperations.PopCount(move.Selection);

            return count + 2 * move.Card.Points + (count == table.Count ? 4 : 0);
        }
    }

    private readonly record struct PositionValue(double First, double Second, double Third, double Fourth)
    {
        public double ForPlayer(int player) => player switch { 0 => First, 1 => Second, 2 => Third, _ => Fourth };

        public static PositionValue FromGame(Game game)
        {
            Span<double> points = stackalloc double[4];

            if (game.Scores is { } scores)
            {
                for (var player = 0; player < scores.Count; player++)
                {
                    points[player] = scores[player].Total;
                }
            }
            else
            {
                ProjectPoints(game, points);
            }

            Span<double> margins = stackalloc double[4];
            margins.Clear();

            for (var player = 0; player < game.PlayerCount; player++)
            {
                var strongestOpponent = double.NegativeInfinity;

                for (var opponent = 0; opponent < game.PlayerCount; opponent++)
                {
                    if (opponent == player)
                    {
                        continue;
                    }

                    strongestOpponent = Math.Max(strongestOpponent, points[opponent]);
                }

                margins[player] = points[player] - strongestOpponent;
            }

            return new PositionValue(margins[0], margins[1], margins[2], margins[3]);
        }

        private static void ProjectPoints(Game game, Span<double> points)
        {
            Span<int> cards = stackalloc int[4];
            Span<int> spades = stackalloc int[4];
            var remainingCards = 52;
            var remainingSpades = 13;

            for (var player = 0; player < game.PlayerCount; player++)
            {
                var captured = game.Captured(player);
                cards[player] = captured.Count;
                points[player] = game.Sweeps(player);

                foreach (var card in captured)
                {
                    spades[player] += card.Suit is Suit.Spades ? 1 : 0;
                    points[player] += card.Points;
                }

                remainingCards -= cards[player];
                remainingSpades -= spades[player];
            }

            for (var player = 0; player < game.PlayerCount; player++)
            {
                points[player] += game.CardMajorityPoints * MajorityEstimate(cards[..game.PlayerCount], player, remainingCards);
                points[player] += 2 * MajorityEstimate(spades[..game.PlayerCount], player, remainingSpades);
            }
        }

        private static double MajorityEstimate(ReadOnlySpan<int> counts, int player, int remaining)
        {
            var rival = 0;

            for (var opponent = 0; opponent < counts.Length; opponent++)
            {
                if (opponent == player)
                {
                    continue;
                }

                rival = Math.Max(rival, counts[opponent]);
            }

            var lead = counts[player] - rival;

            return lead == 0 ? 0 : 0.5 * lead / (Math.Abs(lead) + Math.Sqrt(remaining));
        }
    }
}
