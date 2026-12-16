using System.Numerics;

namespace Byggkasino.Strategies;

public sealed class WeightedStrategy(StrategyParameters parameters) : IPlayerStrategy
{
    public Move ChooseMove(StrategyContext context, Random random)
    {
        var tableWeights = context.Table.Select(entry => entry.Cards.Sum(Weight)).ToArray();
        var total = tableWeights.Sum();
        var unknown = new int[17];
        foreach (var card in context.UnseenCards)
        {
            unknown[card.HandValue]++;
        }

        var threat = OpponentMatchChance(context, unknown);
        var knownOpponentValues = 0;

        if (context.CurrentPlayer is int currentPlayer)
        {
            foreach (var entry in context.Table)
            {
                if (entry.IsBuild && entry.Owner >= 0 && entry.Owner != currentPlayer)
                {
                    knownOpponentValues |= 1 << entry.Value;
                }
            }
        }

        var nextHandSize = context.NextPlayerHandSize ?? context.OpponentHandSize;
        var assessSweeps = parameters.OpponentSweep > 0 && context.LastTurn is false && nextHandSize > 0;
        var capturableValueCards = context.LegalMoves.Where(move => move.Kind is MoveKind.Capture && move.Card.Points > 0).Select(move => move.Card).ToHashSet();
        var sweepRisks = new Dictionary<(MoveKind Kind, ulong Selection, int AddedValue), double>();
        var best = context.LegalMoves[0];
        var bestValue = double.NegativeInfinity;
        var ties = 0;

        foreach (var move in context.LegalMoves)
        {
            if (move.Kind is MoveKind.Trail && capturableValueCards.Contains(move.Card))
            {
                continue;
            }

            var selected = move.Selection;
            var selectedWeight = 0.0;
            var totalBuildValue = move.Card.Rank;

            while (selected is not 0)
            {
                var index = BitOperations.TrailingZeroCount(selected);
                selectedWeight += tableWeights[index];
                totalBuildValue += context.Table[index].TotalValue;
                selected &= selected - 1;
            }

            var cardWeight = Weight(move.Card);
            var remaining = total - selectedWeight;
            var all = BitOperations.PopCount(move.Selection) == context.Table.Count;
            var buildCaptureValues = move.Kind == MoveKind.Build ? TableEntry.BuildCaptureValues(move.BuildValue, totalBuildValue) : 0;
            var buildThreat = 0.0;

            if (move.Kind == MoveKind.Build)
            {
                buildThreat = (knownOpponentValues & buildCaptureValues) is not 0
                    ? 1
                    : MatchChance(context.UnseenCards.Count, MatchingCards(unknown, buildCaptureValues), context.OpponentHandSize);
            }

            var retention = parameters.Retain * (cardWeight + Math.Max(0, move.Card.HandValue - 9) * 0.06);
            var score = move.Kind switch
            {
                MoveKind.Capture => selectedWeight + cardWeight + (all ? parameters.Sweep : 0) +
                                    (context.LastTurn && context.SideHadLastCapture is false ? remaining * parameters.Endgame : 0),
                MoveKind.Build => parameters.Build * (selectedWeight + cardWeight) * (1 - buildThreat) -
                                  parameters.Risk * buildThreat * (selectedWeight + cardWeight),
                _ => -parameters.Risk * cardWeight * TrailRisk(move.Card, context.Table, threat)
                     + (context.LastTurn && context.SideHadLastCapture ? cardWeight : 0)
            };
            score -= retention;

            if (assessSweeps)
            {
                var addedValue = move.Kind switch { MoveKind.Build => totalBuildValue, MoveKind.Trail => move.Card.Rank, _ => 0 };
                var outcome = (move.Kind, move.Selection, addedValue);

                if (sweepRisks.TryGetValue(outcome, out var risk) is false)
                {
                    risk = OpponentSweepRisk(context, move, addedValue, unknown, nextHandSize);
                    sweepRisks.Add(outcome, risk);
                }

                score -= parameters.OpponentSweep * risk;
            }

            if (score > bestValue)
            {
                best = move;
                bestValue = score;
                ties = 1;
            }
            else if (score == bestValue && random.Next(++ties) == 0)
            {
                best = move;
            }
        }

        return best;
    }

    private double Weight(Card card) => parameters.Card + (card.Suit == Suit.Spades ? parameters.Spade : 0) + card.Points * parameters.Special;

    private static double[] OpponentMatchChance(StrategyContext context, int[] unknown)
    {
        var result = new double[17];
        for (var value = 2; value < result.Length; value++)
        {
            result[value] = MatchChance(context.UnseenCards.Count, unknown[value], context.OpponentHandSize);
        }

        return result;
    }

    private static double MatchChance(int unseenCount, int matches, int handSize)
    {
        var misses = 1.0;

        for (var draw = 0; draw < Math.Min(unseenCount, handSize); draw++)
        {
            misses *= Math.Max(0, unseenCount - matches - draw) / (double)(unseenCount - draw);
        }

        return 1 - misses;
    }

    private static int MatchingCards(int[] unknown, int values)
    {
        var matches = 0;

        while (values is not 0)
        {
            matches += unknown[BitOperations.TrailingZeroCount((uint)values)];
            values &= values - 1;
        }

        return matches;
    }

    private static double OpponentSweepRisk(StrategyContext context, Move move, int addedValue, int[] unknown, int nextHandSize)
    {
        const int allCaptureValues = 0x1FFFC;
        var possibleValues = allCaptureValues;
        var knownValues = 0;
        var looseValues = new List<int>();
        var builds = new List<TableEntry>();

        if (move.Kind == MoveKind.Build)
        {
            var build = new TableEntry([], move.BuildValue, addedValue / move.BuildValue);
            builds.Add(build);
            possibleValues &= PossibleValues(build);
        }
        else if (move.Kind == MoveKind.Trail)
        {
            looseValues.Add(addedValue);
        }

        for (var index = 0; index < context.Table.Count; index++)
        {
            var entry = context.Table[index];

            if (entry.IsBuild && entry.Owner == context.NextPlayer)
            {
                knownValues |= 1 << entry.Value;
            }

            if ((move.Selection & (1UL << index)) is not 0)
            {
                continue;
            }

            if (entry.IsBuild is false)
            {
                looseValues.Add(entry.Value);
                continue;
            }

            builds.Add(entry);
            possibleValues &= PossibleValues(entry);

            if (possibleValues == 0)
            {
                return 0;
            }
        }

        if (builds.Count == 0 && looseValues.Count == 0)
        {
            return 0;
        }

        var matches = 0;
        while (possibleValues is not 0)
        {
            var value = BitOperations.TrailingZeroCount((uint)possibleValues);
            var known = (knownValues & (1 << value)) is not 0;
            possibleValues &= possibleValues - 1;

            if ((known || unknown[value] > 0) && MoveRules.CanCaptureAll(looseValues, builds, value))
            {
                if (known)
                {
                    return 1;
                }

                matches += unknown[value];
            }
        }

        return MatchChance(context.UnseenCards.Count, matches, nextHandSize);

        static int PossibleValues(TableEntry entry) => entry.Parts == 1 ? allCaptureValues & (-1 << entry.Value) : entry.CaptureValues;
    }

    private static double TrailRisk(Card card, IReadOnlyList<TableEntry> table, double[] threat)
    {
        var reachable = 1 << card.Rank;
        foreach (var entry in table)
        {
            if (entry.IsBuild is false)
            {
                reachable |= (reachable << entry.Value) & 0x1FFFF;
            }
        }

        var risk = 0.0;
        for (var value = 2; value <= 16; value++)
        {
            if ((reachable & (1 << value)) is not 0)
            {
                risk = Math.Max(risk, threat[value] * (value == card.Rank ? 1 : 0.65));
            }
        }

        return risk;
    }
}
