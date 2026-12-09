namespace Byggkasino;

public sealed record Score(int Cards, int Spades, int CardMajority, int SpadeMajority, int SpecialCards, int Sweeps)
{
    public int Aces { get; init; }
    public int LittleTwoPoints { get; init; }
    public int BigTenPoints { get; init; }
    public int Total => CardMajority + SpadeMajority + SpecialCards + Sweeps;

    public static IReadOnlyList<Score> Calculate(IReadOnlyList<IReadOnlyList<Card>> piles, IReadOnlyList<int> sweeps) => Calculate(piles, sweeps, 1);

    public static IReadOnlyList<Score> Calculate(IReadOnlyList<IReadOnlyList<Card>> piles, IReadOnlyList<int> sweeps, int cardMajorityPoints)
    {
        var spades = piles.Select(pile => pile.Count(card => card.Suit == Suit.Spades)).ToArray();
        var cardWinner = UniqueLeader(piles.Select(pile => pile.Count));
        var spadeWinner = UniqueLeader(spades);

        return Array.AsReadOnly(piles.Select((pile, side) => new Score(pile.Count, spades[side], side == cardWinner ? cardMajorityPoints : 0, side == spadeWinner ? 2 : 0, pile.Sum(card => card.Points), sweeps[side])
        {
            Aces = pile.Count(card => card.Rank == 1),
            LittleTwoPoints = pile.Contains(new Card(Suit.Spades, 2)) ? 1 : 0,
            BigTenPoints = pile.Contains(new Card(Suit.Diamonds, 10)) ? 2 : 0
        }).ToArray());
    }

    private static int UniqueLeader(IEnumerable<int> counts)
    {
        var values = counts.ToArray();
        var maximum = values.Max();

        return values.Count(value => value == maximum) == 1 ? Array.IndexOf(values, maximum) : -1;
    }
}
