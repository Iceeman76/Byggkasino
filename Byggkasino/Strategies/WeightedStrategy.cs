using System.Numerics;

namespace Byggkasino.Strategies;

public sealed class WeightedStrategy(StrategyParameters parameters) : IPlayerStrategy
{
    private const int CaptureValueMask = (1 << 17) - 1;

    internal bool CanSeeOpponentHands { get; init; }

    public Move ChooseMove(StrategyContext context, Random random) => Evaluate(context, random, null).Best.Move;

    internal (MoveEvaluation Played, MoveEvaluation Best) CompareMoves(StrategyContext context, Move move) => Evaluate(context, new Random(0), move);

    public readonly record struct MoveEvaluation(Move Move, double Score, double SweepRisk, double Exposure, double Retention);

    private (MoveEvaluation Played, MoveEvaluation Best) Evaluate(StrategyContext context, Random random, Move? playedMove)
    {
        var tableWeights = context.Table.Select(entry => entry.Cards.Sum(Weight)).ToArray();
        var lastCaptureBonus = context is { LastTurn: true, SideHadLastCapture: false } ? tableWeights.Sum() * parameters.Endgame : 0;
        var unknown = UnseenValues(context);
        var covers = CoverKnowledge.Create(context, unknown);
        var threat = OpponentMatchChance(context, unknown, covers);
        var knownOpponentValues = 0;
        var knownNextPlayerValues = covers?.NextPlayerValues ?? 0;

        if (context.RevealedHandValues is null && context.CurrentPlayer is { } currentPlayer)
        {
            foreach (var entry in context.Table)
            {
                if (entry is { IsBuild: true, Owner: >= 0 } && entry.Owner != currentPlayer)
                {
                    var cover = 1 << entry.Value;
                    knownOpponentValues |= cover;

                    if (entry.Owner == context.NextPlayer)
                    {
                        knownNextPlayerValues |= cover;
                    }
                }
            }
        }

        var nextHandSize = context.NextPlayerHandSize ?? context.OpponentHandSize;
        var assessSweeps = parameters.OpponentSweep > 0 && context.LastTurn is false && nextHandSize > 0;
        var assessKnownTrailCaptures = parameters.Risk > 0 && context.LastTurn is false && nextHandSize > 0 && knownNextPlayerValues is not 0;
        var looseGroupWeights = assessKnownTrailCaptures ? LooseGroupWeights(context.Table, tableWeights) : [];
        var capturableValueCards = context.LegalMoves.Where(move => move.Kind is MoveKind.Capture && move.Card.Points > 0).Select(move => move.Card).ToHashSet();
        var wholeTable = (1UL << context.Table.Count) - 1;
        var sweepCards = parameters is { Build: > 1, Sweep: > 0 }
            ? context.LegalMoves.Where(move => move.Kind is MoveKind.Capture && move.Selection == wholeTable).Select(move => move.Card).ToHashSet()
            : [];
        var sweepRisks = new Dictionary<(MoveKind Kind, ulong Selection, int AddedValue), double>();
        var best = new MoveEvaluation(context.LegalMoves[0], double.NegativeInfinity, 0, 0, 0);
        var played = default(MoveEvaluation);
        var ties = 0;
        var moves = playedMove is { } extra && context.LegalMoves.Contains(extra) is false ? context.LegalMoves.Append(extra) : context.LegalMoves;

        foreach (var move in moves)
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
            var all = move.Selection == wholeTable;
            var buildThreat = 0.0;

            if (move.Kind == MoveKind.Build)
            {
                var buildCaptureValues = CapturingValuesForBuild(context.Table, move, totalBuildValue);
                buildThreat = (knownOpponentValues & buildCaptureValues) is not 0
                    ? 1
                    : covers?.Chance(buildCaptureValues, nextPlayerOnly: false) ??
                      MatchChance(context.UnseenCards.Count, MatchingCards(unknown, buildCaptureValues), context.OpponentHandSize);
            }

            var retention = parameters.Retain * (cardWeight + Math.Max(0, move.Card.HandValue - 9) * 0.06);
            var exposure = move.Kind switch
            {
                MoveKind.Capture => 0,
                MoveKind.Build => parameters.Risk * buildThreat * (selectedWeight + cardWeight),
                _ => parameters.Risk * TrailRisk(move.Card, cardWeight, context.Table, threat, looseGroupWeights, knownNextPlayerValues)
            };
            var score = move.Kind switch
            {
                MoveKind.Capture => selectedWeight + cardWeight + (all ? parameters.Sweep : 0) + lastCaptureBonus,
                MoveKind.Build => (sweepCards.Contains(move.Card) ? 1 : parameters.Build) * (selectedWeight + cardWeight) * (1 - buildThreat) - exposure,
                _ => -exposure + (context is { LastTurn: true, SideHadLastCapture: true } ? cardWeight : 0)
            };
            score -= retention;
            var sweepRisk = 0.0;

            if (assessSweeps)
            {
                var addedValue = move.Kind switch { MoveKind.Build => totalBuildValue, MoveKind.Trail => move.Card.Rank, _ => 0 };
                var outcome = (move.Kind, move.Selection, addedValue);

                if (sweepRisks.TryGetValue(outcome, out var risk) is false)
                {
                    risk = OpponentSweepRisk(context, move, addedValue, unknown, nextHandSize, covers);
                    sweepRisks.Add(outcome, risk);
                }

                score -= parameters.OpponentSweep * risk;
                sweepRisk = risk;
            }

            var evaluation = new MoveEvaluation(move, score, sweepRisk, exposure, retention);

            if (move == playedMove)
            {
                played = evaluation;
            }

            if (score > best.Score)
            {
                best = evaluation;
                ties = 1;
            }
            else if (score == best.Score && random.Next(++ties) == 0)
            {
                best = evaluation;
            }
        }

        return (played, best);
    }

    private double Weight(Card card) => parameters.Card + (card.Suit == Suit.Spades ? parameters.Spade : 0) + card.Points * parameters.Special;

    private static int CapturingValuesForBuild(IReadOnlyList<TableEntry> table, Move move, int totalBuildValue)
    {
        var values = TableEntry.BuildCaptureValues(move.BuildValue, totalBuildValue);

        if (totalBuildValue >= 16)
        {
            return values;
        }

        var combinedValues = 1 << totalBuildValue;

        for (var index = 0; index < table.Count; index++)
        {
            var entry = table[index];

            if ((move.Selection & (1UL << index)) == 0 && entry.TotalValue <= 16 - totalBuildValue)
            {
                combinedValues |= (combinedValues << entry.TotalValue) & CaptureValueMask;
            }
        }

        return values | combinedValues;
    }

    private static int[] UnseenValues(StrategyContext context)
    {
        var values = new int[17];

        foreach (var card in context.UnseenCards)
        {
            values[card.HandValue]++;
        }

        return values;
    }

    private static double[] OpponentMatchChance(StrategyContext context, int[] unknown, CoverKnowledge? covers)
    {
        var result = new double[17];
        for (var value = 2; value < result.Length; value++)
        {
            result[value] = covers?.Chance(1 << value, nextPlayerOnly: false) ??
                            MatchChance(context.UnseenCards.Count, unknown[value], context.OpponentHandSize);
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

    internal static double OpponentSweepRisk(StrategyContext context, Move move, int addedValue)
    {
        var nextHandSize = context.NextPlayerHandSize ?? context.OpponentHandSize;

        if (context.LastTurn || nextHandSize == 0)
        {
            return 0;
        }

        var unknown = UnseenValues(context);

        return OpponentSweepRisk(context, move, addedValue, unknown, nextHandSize, CoverKnowledge.Create(context, unknown));
    }

    private static double OpponentSweepRisk(StrategyContext context, Move move, int addedValue, int[] unknown, int nextHandSize, CoverKnowledge? covers)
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

            if (context.RevealedHandValues is null && entry.IsBuild && entry.Owner == context.NextPlayer)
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
        var sweepValues = 0;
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
                sweepValues |= 1 << value;
            }
        }

        return covers?.Chance(sweepValues, nextPlayerOnly: true) ?? MatchChance(context.UnseenCards.Count, matches, nextHandSize);

        static int PossibleValues(TableEntry entry) => entry.CaptureValues |
            (entry.TotalValue < 16 ? allCaptureValues & (-1 << entry.TotalValue) : 0);
    }

    private sealed record CoverKnowledge(int[] Unknown, int UnassignedCount, int OpponentSlots, int NextPlayerSlots, int OpponentValues, int NextPlayerValues)
    {
        public static CoverKnowledge? Create(StrategyContext context, int[] unknown)
        {
            if (context.RevealedHandValues is { } revealed)
            {
                return new CoverKnowledge(unknown, 0, 0, 0, revealed.Opponents, revealed.NextPlayer);
            }

            if (context.CurrentPlayer is not { } current || context.NextPlayer is not { } next || context.KnownCoverValues.Count == 0)
            {
                return null;
            }

            var unassigned = (int[])unknown.Clone();
            var unassignedCount = context.UnseenCards.Count;
            var opponentSlots = context.OpponentHandSize;
            var nextValues = context.KnownCoverValues[next];
            var nextSlots = (context.NextPlayerHandSize ?? opponentSlots) - BitOperations.PopCount((uint)nextValues);
            var opponentValues = 0;

            for (var player = 0; player < context.KnownCoverValues.Count; player++)
            {
                if (player == current)
                {
                    continue;
                }

                var required = context.KnownCoverValues[player];
                opponentValues |= required;

                while (required is not 0)
                {
                    unassigned[BitOperations.TrailingZeroCount((uint)required)]--;
                    unassignedCount--;
                    opponentSlots--;
                    required &= required - 1;
                }
            }

            return new CoverKnowledge(unassigned, unassignedCount, opponentSlots, nextSlots, opponentValues, nextValues);
        }

        public double Chance(int values, bool nextPlayerOnly)
        {
            var known = nextPlayerOnly ? NextPlayerValues : OpponentValues;
            var slots = nextPlayerOnly ? NextPlayerSlots : OpponentSlots;

            return (known & values) is not 0 ? 1 : MatchChance(UnassignedCount, MatchingCards(Unknown, values), slots);
        }
    }

    private static double[] LooseGroupWeights(IReadOnlyList<TableEntry> table, double[] tableWeights)
    {
        var weights = new double[17];
        Array.Fill(weights, double.NegativeInfinity);
        weights[0] = 0;

        for (var index = 0; index < table.Count; index++)
        {
            var entry = table[index];

            if (entry.IsBuild)
            {
                continue;
            }

            for (var sum = weights.Length - 1; sum >= entry.Value; sum--)
            {
                weights[sum] = Math.Max(weights[sum], weights[sum - entry.Value] + tableWeights[index]);
            }
        }

        return weights;
    }

    private static double TrailRisk(Card card, double cardWeight, IReadOnlyList<TableEntry> table, double[] threat, double[] looseGroupWeights, int knownNextPlayerValues)
    {
        var reachable = 1 << card.Rank;
        foreach (var entry in table)
        {
            if (entry.IsBuild is false)
            {
                reachable |= (reachable << entry.Value) & CaptureValueMask;
            }
        }

        var risk = 0.0;
        for (var value = 2; value <= 16; value++)
        {
            var valueMask = 1 << value;

            if ((reachable & valueMask) is 0)
            {
                continue;
            }

            var knownCover = looseGroupWeights.Length > 0 && (knownNextPlayerValues & valueMask) is not 0;
            var captureRisk = knownCover ? cardWeight + looseGroupWeights[value - card.Rank] : cardWeight * threat[value] * (value == card.Rank ? 1 : 0.65);
            risk = Math.Max(risk, captureRisk);
        }

        return risk;
    }
}
