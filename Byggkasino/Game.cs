using Byggkasino.Strategies;

namespace Byggkasino;

public sealed class Game
{
    private readonly Card[] deck;
    private readonly List<Card>[] hands;
    private readonly List<Card>[] captured;
    private readonly int[] knownCoverValues;
    private readonly IReadOnlyList<Card>[] handViews;
    private readonly IReadOnlyList<Card>[] capturedViews;
    private readonly List<TableEntry> table = [];
    private readonly HashSet<Card> publicCards = [];
    private readonly IReadOnlyList<Card>[] sweepViews;
    private readonly List<Card>[] sweeps;
    private int deckPosition;
    private int? lastCapture;
    private IReadOnlyList<Move>? moveCandidates;

    public Game(int playerCount, int dealer, Random random)
    {
        if (playerCount is < 2 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(playerCount));
        }

        Dealer = dealer;
        PlayerCount = playerCount;
        CurrentPlayer = OpeningPlayer;
        deck = [.. Card.Deck];
        hands = CreatePiles(playerCount);
        captured = CreatePiles(playerCount);
        knownCoverValues = new int[playerCount];
        handViews = PileViews(hands);
        capturedViews = PileViews(captured);
        sweeps = CreatePiles(playerCount);
        sweepViews = PileViews(sweeps);
        Table = table.AsReadOnly();
        random.Shuffle(deck);
        Deal();
    }

    private Game(Game source, bool searching = false)
    {
        Dealer = source.Dealer;
        PlayerCount = source.PlayerCount;
        CurrentPlayer = source.CurrentPlayer;
        Packet = source.Packet;
        CardMajorityPoints = source.CardMajorityPoints;
        Scores = source.Scores;
        deck = source.deck;
        deckPosition = source.deckPosition;
        lastCapture = source.lastCapture;
        table.AddRange(source.table);
        Table = table.AsReadOnly();
        hands = CopyPiles(source.hands);
        captured = CopyPiles(source.captured);
        knownCoverValues = searching ? [] : [.. source.knownCoverValues];
        sweeps = CopyPiles(source.sweeps);
        handViews = PileViews(hands);
        capturedViews = PileViews(captured);
        sweepViews = PileViews(sweeps);

        if (searching is false)
        {
            publicCards.UnionWith(source.publicCards);
        }
    }

    public int Dealer { get; }
    public int PlayerCount { get; }
    public int OpeningPlayer => (Dealer + 1) % PlayerCount;
    public int CurrentPlayer { get; private set; }
    public int Packet { get; private set; }
    public int PacketCount => 12 / PlayerCount;
    public int RemainingDeck => deck.Length - deckPosition;
    public int CardMajorityPoints { get; init; } = 1;
    public IReadOnlyList<TableEntry> Table { get; }
    public IReadOnlyList<Score>? Scores { get; private set; }
    public bool Finished => Scores is not null;
    public IReadOnlyList<Move> MoveCandidates => moveCandidates ??= Finished ? [] : Array.AsReadOnly(Rules().CandidateMoves().ToArray());

    public IEnumerable<Move> MatchingMoves(Card card, ulong selection) => Finished ? [] : Rules().MatchingMoves(card, selection);
    public IEnumerable<Move> BuildCompletions(Card card, ulong selection) => Finished || Hand(CurrentPlayer).Contains(card) is false
        ? []
        : Rules().BuildMoves(card).Where(move => move.Selection != selection && (move.Selection & selection) == selection).DistinctBy(MoveOutcome);
    public bool CaptureNeedsMoreCards(Card card, ulong selection) => Finished is false && Rules().CaptureNeedsMoreCards(card, selection);
    public bool IsOnlyLegalMove(Move move) => MoveCandidates is [var candidate] && candidate == move && Rules().LegalMoves().All(legalMove => legalMove == move);
    public TableEntry PreviewBuild(Move move) => Rules().CreateBuild(IncludeCoveredBuilds(move));

    public IReadOnlyList<Card> Hand(int player) => handViews[player];
    public IReadOnlyList<Card> Captured(int player) => capturedViews[player];
    public int Sweeps(int player) => sweeps[player].Count;
    public IReadOnlyList<Card> SweepCards(int player) => sweepViews[player];
    internal Game Copy() => new(this);
    internal IEnumerable<Move> SearchMoves => MoveCandidates.DistinctBy(MoveOutcome);
    internal bool PacketComplete => hands[CurrentPlayer].Count == 0;

    public Move ChooseMove(IPlayerStrategy strategy, Random random) => strategy is CheaterStrategy cheater
        ? cheater.ChooseMove(this, random)
        : strategy.ChooseMove(CreateStrategyContext(strategy is WeightedStrategy { CanSeeOpponentHands: true }), random);

    internal Game Explore(Move move)
    {
        var position = new Game(this, searching: true);
        position.Apply(move, searching: true);

        return position;
    }

    public (WeightedStrategy.MoveEvaluation Played, WeightedStrategy.MoveEvaluation Best) CompareMoves(WeightedStrategy strategy, Move move)
    {
        var context = CreateStrategyContext();
        var playedOutcome = MoveOutcome(move);
        var legalMovesByOutcome = new Dictionary<Move, Move>();

        foreach (var candidate in context.LegalMoves)
        {
            legalMovesByOutcome.TryAdd(MoveOutcome(candidate), candidate);
        }

        var (played, best) = strategy.CompareMoves(context with { LegalMoves = legalMovesByOutcome.Keys.ToArray() }, playedOutcome);
        var bestMove = best.Move == playedOutcome ? move : legalMovesByOutcome[best.Move];

        return (played with { Move = move }, best with { Move = bestMove });
    }

    public double OpponentSweepRisk(Move move)
    {
        var playedMove = MoveOutcome(move);
        var addedValue = playedMove.Kind switch
        {
            MoveKind.Build => playedMove.Card.Rank + MoveRules.SelectedIndices(playedMove.Selection).Sum(index => Table[index].TotalValue),
            MoveKind.Trail => playedMove.Card.Rank,
            _ => 0
        };

        return WeightedStrategy.OpponentSweepRisk(CreateStrategyContext(), playedMove, addedValue);
    }

    private StrategyContext CreateStrategyContext(bool revealOpponentHands = false)
    {
        var oppositionCards = hands.Sum(hand => hand.Count) - hands[CurrentPlayer].Count;
        var unseen = Card.Deck.Where(card => publicCards.Contains(card) is false && hands[CurrentPlayer].Contains(card) is false).ToArray();
        var lastTurn = RemainingDeck == 0 && hands.Sum(hand => hand.Count) == 1;
        var next = (CurrentPlayer + 1) % PlayerCount;
        var nextHandSize = hands[next].Count == 0 && RemainingDeck > 0 ? 4 : hands[next].Count;
        return new StrategyContext(Table, MoveCandidates, Array.AsReadOnly(unseen), oppositionCards, lastTurn, lastCapture == CurrentPlayer)
        {
            CurrentPlayer = CurrentPlayer,
            NextPlayer = next,
            NextPlayerHandSize = nextHandSize,
            KnownCoverValues = Array.AsReadOnly((int[])knownCoverValues.Clone()),
            RevealedHandValues = revealOpponentHands && hands[next].Count == nextHandSize ? RevealHandValues(next) : null
        };
    }

    private (int Opponents, int NextPlayer) RevealHandValues(int nextPlayer)
    {
        var opponentValues = 0;
        var nextValues = 0;

        for (var player = 0; player < PlayerCount; player++)
        {
            if (player == CurrentPlayer)
            {
                continue;
            }

            var handValues = hands[player].Aggregate(0, (values, card) => values | (1 << card.HandValue));
            opponentValues |= handValues;

            if (player == nextPlayer)
            {
                nextValues = handValues;
            }
        }

        return (opponentValues, nextValues);
    }

    public TurnResult Play(Move move)
    {
        if (MatchingMoves(move.Card, move.Selection).Contains(move) is false)
        {
            throw new InvalidOperationException("The move is not legal.");
        }

        return Apply(move, searching: false)!;
    }

    private TurnResult? Apply(Move move, bool searching)
    {
        var player = CurrentPlayer;
        var playedMove = MoveOutcome(move);
        var build = move.Kind is MoveKind.Build ? Rules().CreateBuild(playedMove) : null;
        var indices = MoveRules.SelectedIndices(playedMove.Selection).ToArray();
        var cards = searching is false || move.Kind is MoveKind.Capture ? indices.SelectMany(index => table[index].Cards).Append(move.Card).ToArray() : [];
        hands[player].Remove(move.Card);

        foreach (var index in indices.Reverse())
        {
            table.RemoveAt(index);
        }

        var sweep = move.Kind == MoveKind.Capture && table.Count == 0;
        var sweepCancelled = false;
        switch (move.Kind)
        {
            case MoveKind.Capture:
                captured[player].AddRange(cards);
                lastCapture = player;

                if (sweep)
                {
                    sweepCancelled = RecordSweep(player, move.Card);
                }

                break;
            case MoveKind.Build:
                table.Add(build!);
                break;
            case MoveKind.Trail:
                table.Add(TableEntry.Loose(move.Card));
                break;
        }

        CombineCoveredBuilds(player, move.Card.HandValue);

        if (searching)
        {
            Advance(stopAtPacketEnd: true);

            return null;
        }

        publicCards.Add(move.Card);
        knownCoverValues[player] &= ~(1 << move.Card.HandValue);

        if (table.Any(entry => entry.Owner == player && entry.Value == move.Card.HandValue))
        {
            knownCoverValues[player] |= 1 << move.Card.HandValue;
        }

        if (move.Kind is MoveKind.Build)
        {
            knownCoverValues[player] |= 1 << move.BuildValue;
        }

        var result = new TurnResult(player, move, Array.AsReadOnly(cards), sweep) { SweepCancelled = sweepCancelled };

        if (RemainingDeck == 0 && hands.All(hand => hand.Count == 0) && table.Count > 0)
        {
            result = result with { RemainingCardsRecipient = lastCapture ?? Dealer, RemainingCards = Array.AsReadOnly(table.SelectMany(entry => entry.Cards).ToArray()) };
        }

        Advance();

        return result;
    }

    private Move MoveOutcome(Move move) => move.Kind is MoveKind.Build ? IncludeCoveredBuilds(move) : move;

    private Move IncludeCoveredBuilds(Move move)
    {
        if (hands[CurrentPlayer].Count(card => card != move.Card && card.HandValue == move.BuildValue) is not 1)
        {
            return move;
        }

        var selection = move.Selection;

        for (var index = 0; index < table.Count; index++)
        {
            var entry = table[index];

            if (entry.Owner == CurrentPlayer && entry.Value == move.BuildValue)
            {
                selection |= 1UL << index;
            }
        }

        return move with { Selection = selection };
    }

    private void CombineCoveredBuilds(int player, int value)
    {
        if (hands[player].Count(card => card.HandValue == value) is not 1)
        {
            return;
        }

        var indices = Enumerable.Range(0, table.Count).Where(index => table[index].Owner == player && table[index].Value == value).ToArray();

        if (indices.Length < 2)
        {
            return;
        }

        var builds = indices.Select(index => table[index]).ToArray();
        table[indices[0]] = builds[0] with { Cards = Array.AsReadOnly(builds.SelectMany(build => build.Cards).ToArray()), Parts = builds.Sum(build => build.Parts) };

        foreach (var index in indices.Skip(1).Reverse())
        {
            table.RemoveAt(index);
        }
    }

    private static List<Card>[] CreatePiles(int count) => Enumerable.Range(0, count).Select(_ => new List<Card>()).ToArray();
    private static List<Card>[] CopyPiles(List<Card>[] piles) => piles.Select(pile => new List<Card>(pile)).ToArray();
    private static IReadOnlyList<Card>[] PileViews(List<Card>[] piles) => piles.Select(pile => (IReadOnlyList<Card>)pile.AsReadOnly()).ToArray();
    private MoveRules Rules() => new(Table, Hand(CurrentPlayer), CurrentPlayer, false);

    private bool RecordSweep(int player, Card card)
    {
        sweeps[player].Add(card);

        if (sweeps.Any(pile => pile.Count == 0))
        {
            return false;
        }

        foreach (var pile in sweeps)
        {
            pile.RemoveAt(pile.Count - 1);
        }

        return true;
    }

    private void Deal()
    {
        Array.Clear(knownCoverValues);

        for (var pass = 0; pass < 2; pass++)
        {
            for (var offset = 1; offset <= PlayerCount; offset++)
            {
                var player = (Dealer + offset) % PlayerCount;
                hands[player].Add(deck[deckPosition++]);
                hands[player].Add(deck[deckPosition++]);
            }

            if (Packet == 0)
            {
                for (var index = 0; index < 2; index++)
                {
                    var card = deck[deckPosition++];
                    table.Add(TableEntry.Loose(card));
                    publicCards.Add(card);
                }
            }
        }

        Packet++;
    }

    private void Advance(bool stopAtPacketEnd = false)
    {
        moveCandidates = null;
        CurrentPlayer = (CurrentPlayer + 1) % PlayerCount;

        if (hands[CurrentPlayer].Count > 0)
        {
            return;
        }

        if (RemainingDeck > 0)
        {
            if (stopAtPacketEnd is false)
            {
                Deal();
            }

            return;
        }

        captured[lastCapture ?? Dealer].AddRange(table.SelectMany(entry => entry.Cards));
        table.Clear();
        Scores = Score.Calculate(capturedViews, sweeps.Select(cards => cards.Count).ToArray(), CardMajorityPoints);
    }
}
