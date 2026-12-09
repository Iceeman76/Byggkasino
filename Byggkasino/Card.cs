namespace Byggkasino;

public enum Suit { Clubs, Diamonds, Hearts, Spades }

public readonly record struct Card(Suit Suit, int Rank)
{
    public static IReadOnlyList<Card> Deck { get; } = Array.AsReadOnly(
        (from suit in Enum.GetValues<Suit>() from rank in Enumerable.Range(1, 13) select new Card(suit, rank)).ToArray());

    public int HandValue => (Suit, Rank) switch
    {
        (Suit.Diamonds, 10) => 16,
        (Suit.Spades, 2) => 15,
        (_, 1) => 14,
        _ => Rank
    };

    public int Points => HandValue switch { 16 => 2, 14 or 15 => 1, _ => 0 };
    public bool IsRed => Suit is Suit.Diamonds or Suit.Hearts;
    public string Label => Rank switch { 1 => "E", 11 => "Kn", 12 => "D", 13 => "K", _ => Rank.ToString() };
    public string Symbol => Suit switch { Suit.Clubs => "♣", Suit.Diamonds => "♦", Suit.Hearts => "♥", _ => "♠" };
    public override string ToString() => $"{Label}{Symbol}";
}
