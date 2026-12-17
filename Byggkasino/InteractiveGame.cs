namespace Byggkasino;

public sealed class InteractiveGame
{
    private readonly Random random;
    private readonly bool singleDeal;
    private readonly int[] totals;
    private int[] seats;
    private int dealer;

    public InteractiveGame(int playerCount, bool singleDeal, Random random, bool requireCompleteCapture = false) : this(playerCount, singleDeal, random, random.Next(playerCount), requireCompleteCapture)
    {
    }

    public InteractiveGame(int playerCount, bool singleDeal, Random random, int dealer, bool requireCompleteCapture = false)
    {
        this.random = random;
        this.singleDeal = singleDeal;
        seats = Enumerable.Range(0, playerCount).ToArray();
        totals = new int[playerCount];
        Totals = Array.AsReadOnly(totals);
        this.dealer = dealer;
        Deal = new Game(playerCount, dealer, random, requireCompleteCapture);
    }

    private InteractiveGame(InteractiveGame source)
    {
        random = source.random;
        singleDeal = source.singleDeal;
        totals = [.. source.totals];
        Totals = Array.AsReadOnly(totals);
        seats = [.. source.seats];
        dealer = source.dealer;
        PointTarget = source.PointTarget;
        DealNumber = source.DealNumber;
        Winners = source.Winners;
        Deal = source.Deal.Copy();
    }

    public Game Deal { get; private set; }
    public int? PointTarget { get; init; }
    public int DealNumber { get; private set; } = 1;
    public IReadOnlyList<int> Totals { get; }
    public IReadOnlyList<int> Winners { get; private set; } = [];
    public bool Finished => Winners.Count > 0;
    public int NextCardMajorityPoints => Deal.Scores is { } scores && scores.All(score => score.CardMajority == 0) ? Deal.CardMajorityPoints + 1 : 1;
    public int Seat(int localSeat) => seats[localSeat];
    public int CurrentSeat => Seat(Deal.CurrentPlayer);
    public InteractiveGame Copy() => new(this);

    public TurnResult Play(Move move)
    {
        var seat = CurrentSeat;
        var result = Deal.Play(move);
        result = result with { Player = seat, RemainingCardsRecipient = result.RemainingCardsRecipient is int recipient ? Seat(recipient) : null };

        if (Deal.Scores is { } scores)
        {
            for (var side = 0; side < scores.Count; side++)
            {
                totals[Seat(side)] += scores[side].Total;
            }

            var activeSides = seats;
            var highScore = activeSides.Max(side => totals[side]);
            var leaders = activeSides.Where(side => totals[side] == highScore).ToArray();
            var reachedEnd = singleDeal || (PointTarget is int target ? highScore >= target : totals.Length == 3 ? DealNumber >= 3 : highScore >= 21);

            if (reachedEnd && (singleDeal || leaders.Length == 1))
            {
                Winners = Array.AsReadOnly(leaders);
            }
        }

        return result;
    }

    public void NextDeal()
    {
        if (Deal.Finished is false || Finished)
        {
            throw new InvalidOperationException("The next deal is not available.");
        }

        var previousDealer = seats[dealer];

        if (PointTarget is null && totals.Length == 3 && DealNumber >= 3)
        {
            var highScore = seats.Max(seat => totals[seat]);
            seats = seats.Where(seat => totals[seat] == highScore).ToArray();
        }

        var originalSeatCount = totals.Length;
        dealer = Enumerable.Range(1, originalSeatCount)
            .Select(offset => (previousDealer + offset) % originalSeatCount)
            .Select(seat => Array.IndexOf(seats, seat))
            .First(index => index >= 0);
        DealNumber++;
        Deal = new Game(seats.Length, dealer, random, Deal.RequireCompleteCapture) { CardMajorityPoints = NextCardMajorityPoints };
    }
}
