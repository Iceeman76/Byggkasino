using System.Numerics;

namespace Byggkasino;

public sealed class MoveRules(IReadOnlyList<TableEntry> table, IReadOnlyList<Card> hand, int player, bool partners, bool requireCompleteCapture = false)
{
    private readonly Dictionary<(int Value, bool IncludeSimpleBuilds), IReadOnlyList<ulong>> groupsByValue = [];
    private readonly Dictionary<(int Value, bool IncludeSimpleBuilds), IReadOnlyList<ulong>> combinationsByValue = [];

    public IEnumerable<Move> MatchingMoves(Card card, ulong selection)
    {
        if (hand.Contains(card) is false || (selection >> table.Count) is not 0 || KeepsCommitments(card, selection) is false)
        {
            yield break;
        }

        if (selection == 0)
        {
            yield return new Move(card, MoveKind.Trail);
            yield break;
        }

        var entries = SelectedIndices(selection).Select(index => table[index]).ToArray();
        var free = entries.Where(entry => entry.IsBuild is false).Select(entry => entry.Value).ToArray();
        var builds = entries.Where(entry => entry.IsBuild).ToArray();

        if (CanCaptureAll(free, builds, card.HandValue) && (requireCompleteCapture is false || CompleteCapture(card.HandValue, selection) == selection))
        {
            yield return new Move(card, MoveKind.Capture, selection);
        }

        var cover = hand.Where(other => other != card).Select(other => other.HandValue).ToHashSet();
        foreach (var value in cover.Concat(PartnerValues()).Distinct())
        {
            var raised = builds.Where(entry => entry.Value != value).ToArray();
            var ownCover = cover.Contains(value);

            if (raised.Length == 1 && builds.Length <= 2 && ownCover && CanRaise(raised[0], free, card.Rank, value))
            {
                yield return new Move(card, MoveKind.Build, selection, value);
            }
            else if (raised.Length == 0 && builds.Length <= 1 && (ownCover || (builds.Length == 1 && IsPartnersBuild(builds[0]))) && CanPartition([.. free, card.Rank], value))
            {
                yield return new Move(card, MoveKind.Build, selection, value);
            }
        }
    }

    internal static bool CanCaptureAll(IReadOnlyList<int> free, IReadOnlyList<TableEntry> builds, int value)
    {
        var incomplete = builds.Where(entry => entry.CanBeCapturedWith(value) is false).ToArray();

        if (incomplete.Length == 0)
        {
            return CanPartition(free, value);
        }

        return incomplete.All(entry => entry.Parts is 1) && CanPartition([.. free, .. incomplete.Select(entry => entry.Value)], value);
    }

    private static bool CanRaise(TableEntry build, int[] free, int playedValue, int target)
    {
        if (build.Parts == 1)
        {
            return CanPartition([.. free, build.Value + playedValue], target);
        }

        var matchingCard = Array.IndexOf(free, playedValue);

        return build.Parts == 2 && build.Value + playedValue == target && matchingCard >= 0 && CanPartition(free.Where((_, index) => index != matchingCard).ToArray(), target);
    }

    public IEnumerable<Move> CandidateMoves()
    {
        var freeCount = table.Count(entry => entry.IsBuild is false);
        if (freeCount <= 14)
        {
            return LegalMoves();
        }

        var indices = Enumerable.Range(0, table.Count).ToArray();
        var builds = indices.Where(index => table[index].IsBuild).ToArray();
        var free = indices.Where(index => table[index].IsBuild is false).ToArray();
        var valuable = free.OrderByDescending(index => table[index].Cards[0].Points)
            .ThenByDescending(index => table[index].Cards[0].Suit == Suit.Spades).Take(12);

        return FromSubset([.. builds, .. valuable])
            .Concat(FromSubset([.. builds, .. free.TakeLast(12)]))
            .Concat(requireCompleteCapture ? CompleteCaptures() : [])
            .Distinct();
    }

    private IEnumerable<Move> CompleteCaptures()
    {
        var wholeTable = (1UL << table.Count) - 1;

        foreach (var card in hand)
        {
            var selection = CompleteCapture(card.HandValue, 0);

            if (selection is not 0 && KeepsCommitments(card, selection))
            {
                yield return new Move(card, MoveKind.Capture, selection);
            }

            if (selection != wholeTable)
            {
                foreach (var sweep in MatchingMoves(card, wholeTable).Where(move => move.Kind is MoveKind.Capture))
                {
                    yield return sweep;
                }
            }
        }
    }

    private IEnumerable<Move> FromSubset(int[] indices)
    {
        var rules = new MoveRules(indices.Select(index => table[index]).ToArray(), hand, player, partners, requireCompleteCapture);
        foreach (var move in rules.LegalMoves())
        {
            ulong selection = 0;
            foreach (var index in SelectedIndices(move.Selection))
            {
                selection |= 1UL << indices[index];
            }

            if (requireCompleteCapture && move.Kind is MoveKind.Capture)
            {
                selection = CompleteCapture(move.Card.HandValue, selection);
            }

            yield return move with { Selection = selection };
        }
    }

    internal static bool CanPartition(IReadOnlyList<int> values, int target)
    {
        if (values.Sum() % target is not 0 || values.Any(value => value > target))
        {
            return false;
        }

        var ordered = values.OrderDescending().ToArray();
        HashSet<ulong> failedGroups = [];

        return Search((1UL << ordered.Length) - 1, target, 0);

        bool Search(ulong remaining, int space, int start)
        {
            if (remaining == 0)
            {
                return true;
            }

            if (space == 0)
            {
                return Search(remaining, target, 0);
            }

            if (space == target)
            {
                if (failedGroups.Add(remaining) is false)
                {
                    return false;
                }

                var largest = BitOperations.TrailingZeroCount(remaining);

                return Search(remaining ^ (1UL << largest), target - ordered[largest], largest + 1);
            }

            var previousValue = 0;
            for (var index = start; index < ordered.Length; index++)
            {
                var value = ordered[index];
                var bit = 1UL << index;

                if ((remaining & bit) is not 0 && value <= space && value != previousValue)
                {
                    if (Search(remaining ^ bit, space - value, index + 1))
                    {
                        return true;
                    }

                    previousValue = value;
                }
            }

            return false;
        }
    }

    private IEnumerable<Move> LegalMoves()
    {
        foreach (var card in hand)
        {
            foreach (var selection in CaptureSelections(card.HandValue))
            {
                if (selection is not 0 && KeepsCommitments(card, selection))
                {
                    yield return new Move(card, MoveKind.Capture, selection);
                }
            }

            if (KeepsCommitments(card, 0))
            {
                yield return new Move(card, MoveKind.Trail);
            }

            foreach (var value in hand.Where(other => other != card).Select(other => other.HandValue).Concat(PartnerValues()).Distinct())
            {
                foreach (var selection in BuildSelections(card, value))
                {
                    if (KeepsCommitments(card, selection))
                    {
                        yield return new Move(card, MoveKind.Build, selection, value);
                    }
                }
            }
        }
    }

    public static IEnumerable<int> SelectedIndices(ulong selection)
    {
        while (selection is not 0)
        {
            yield return BitOperations.TrailingZeroCount(selection);
            selection &= selection - 1;
        }
    }

    internal TableEntry CreateBuild(Move move)
    {
        var entries = SelectedIndices(move.Selection).Select(index => table[index]).ToArray();
        var ownCover = hand.Any(card => card != move.Card && card.HandValue == move.BuildValue);
        var owner = ownCover ? player : (player + 2) % 4;
        var total = move.Card.Rank + entries.Sum(entry => entry.TotalValue);
        return new TableEntry(Array.AsReadOnly(entries.SelectMany(entry => entry.Cards).Append(move.Card).ToArray()), move.BuildValue, total / move.BuildValue, owner, player);
    }

    private bool KeepsCommitments(Card card, ulong selection)
    {
        if (hand.Count(other => other.HandValue == card.HandValue) > 1)
        {
            return true;
        }

        for (var index = 0; index < table.Count; index++)
        {
            if (table[index].Owner == player && table[index].Value == card.HandValue && (selection & (1UL << index)) == 0)
            {
                return false;
            }
        }

        return true;
    }

    private IEnumerable<int> PartnerValues() => table.Where(IsPartnersBuild).Select(entry => entry.Value);
    private bool IsPartnersBuild(TableEntry entry) => partners && entry.Owner == (player + 2) % 4;

    private IEnumerable<ulong> CaptureSelections(int value)
    {
        var (matchingBuilds, includeSimpleBuilds) = CaptureOptions(value);
        var combinations = GroupCombinations(value, includeSimpleBuilds);

        if (requireCompleteCapture)
        {
            var groups = Groups(value, includeSimpleBuilds);

            foreach (var combination in combinations.Where(combination => groups.All(group => (combination & group) is not 0)))
            {
                yield return combination | matchingBuilds;
            }

            yield break;
        }

        foreach (var combination in combinations)
        {
            foreach (var capture in IncludeOptional(combination, matchingBuilds))
            {
                yield return capture;
            }
        }
    }

    private ulong CompleteCapture(int value, ulong selection)
    {
        if (selection == (1UL << table.Count) - 1)
        {
            return selection;
        }

        var (matchingBuilds, includeSimpleBuilds) = CaptureOptions(value);
        selection |= matchingBuilds;

        foreach (var group in Groups(value, includeSimpleBuilds))
        {
            if ((selection & group) is 0)
            {
                selection |= group;
            }
        }

        return selection;
    }

    private (ulong MatchingBuilds, bool IncludeSimpleBuilds) CaptureOptions(int value)
    {
        ulong matchingBuilds = 0;
        var includeSimpleBuilds = false;

        for (var index = 0; index < table.Count; index++)
        {
            var entry = table[index];

            if (entry.IsBuild && entry.CanBeCapturedWith(value))
            {
                matchingBuilds |= 1UL << index;
            }
            else if (entry.Parts is 1 && entry.Value < value)
            {
                includeSimpleBuilds = true;
            }
        }

        return (matchingBuilds, includeSimpleBuilds);
    }

    private HashSet<ulong> BuildSelections(Card card, int value)
    {
        HashSet<ulong> selections = [];
        var difference = value - card.Rank;

        if (difference < 0)
        {
            return selections;
        }

        var ownCover = hand.Any(other => other != card && other.HandValue == value);
        var matchingBuilds = MatchingBuilds(value);
        var freeCombinations = GroupCombinations(value);
        var bases = difference == 0 ? new[] { 0UL } : Groups(difference);

        foreach (var basis in bases)
        {
            foreach (var extra in freeCombinations)
            {
                if ((basis & extra) is not 0)
                {
                    continue;
                }

                if (ownCover && (basis | extra) is not 0)
                {
                    selections.Add(basis | extra);
                }

                foreach (var build in SelectedIndices(matchingBuilds))
                {
                    var entry = table[build];

                    if (ownCover || IsPartnersBuild(entry))
                    {
                        selections.Add(basis | extra | (1UL << build));
                    }
                }
            }
        }

        if (ownCover && difference > 0)
        {
            for (var raised = 0; raised < table.Count; raised++)
            {
                var entry = table[raised];
                var missing = difference - entry.Value;

                if (entry.IsBuild is false || missing < 0)
                {
                    continue;
                }

                var additions = entry.Parts switch
                {
                    1 when missing == 0 => [0UL],
                    1 => Groups(missing),
                    2 when missing == 0 => Groups(card.Rank).Where(group => BitOperations.IsPow2(group)),
                    _ => Enumerable.Empty<ulong>()
                };

                foreach (var addition in additions)
                {
                    foreach (var extra in freeCombinations)
                    {
                        if ((addition & extra) is not 0)
                        {
                            continue;
                        }

                        var selection = addition | extra | (1UL << raised);
                        selections.Add(selection);

                        foreach (var match in SelectedIndices(matchingBuilds))
                        {
                            selections.Add(selection | (1UL << match));
                        }
                    }
                }
            }
        }

        return selections;
    }

    private ulong MatchingBuilds(int value)
    {
        ulong result = 0;
        for (var index = 0; index < table.Count; index++)
        {
            if (table[index].IsBuild && table[index].Value == value)
            {
                result |= 1UL << index;
            }
        }

        return result;
    }

    private static IEnumerable<ulong> IncludeOptional(ulong selection, ulong optional)
    {
        for (var subset = optional; ; subset = (subset - 1) & optional)
        {
            yield return selection | subset;

            if (subset == 0)
            {
                yield break;
            }
        }
    }

    private IReadOnlyList<ulong> GroupCombinations(int value, bool includeSimpleBuilds = false)
    {
        var key = (value, includeSimpleBuilds);

        if (combinationsByValue.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var groups = Groups(value, includeSimpleBuilds);
        List<ulong> combinations = [0];
        HashSet<ulong> seen = [0];

        foreach (var group in groups)
        {
            var count = combinations.Count;
            for (var index = 0; index < count; index++)
            {
                var existing = combinations[index];
                if ((existing & group) == 0 && seen.Add(existing | group))
                {
                    combinations.Add(existing | group);
                }
            }
        }

        combinationsByValue.Add(key, combinations);

        return combinations;
    }

    private IReadOnlyList<ulong> Groups(int value, bool includeSimpleBuilds = false)
    {
        var key = (value, includeSimpleBuilds);

        if (groupsByValue.TryGetValue(key, out var cached))
        {
            return cached;
        }

        List<ulong> result = [];
        Search(0, value, 0);
        groupsByValue.Add(key, result);

        return result;

        void Search(int start, int remaining, ulong selection)
        {
            if (remaining == 0)
            {
                result.Add(selection);
                return;
            }

            for (var index = start; index < table.Count; index++)
            {
                var entry = table[index];

                if (entry.Value <= remaining && (entry.IsBuild is false || (includeSimpleBuilds && entry.Parts is 1 && entry.Value < value)))
                {
                    Search(index + 1, remaining - entry.Value, selection | (1UL << index));
                }
            }
        }
    }
}
