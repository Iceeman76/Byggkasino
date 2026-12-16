namespace Byggkasino;

public sealed record OpeningDraw(int Dealer, IReadOnlyList<IReadOnlyList<OpeningDraw.DrawnCard>> Rounds)
{
    public sealed record DrawnCard(int Seat, Card Card);

    public static OpeningDraw Draw(int playerCount, Random random)
    {
        if (playerCount is < 2 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(playerCount));
        }

        var contenders = Enumerable.Range(0, playerCount).ToArray();
        var deck = Card.Deck.ToArray();
        random.Shuffle(deck);
        var nextCard = 0;
        var rounds = new List<IReadOnlyList<DrawnCard>>();

        while (contenders.Length > 1)
        {
            if (deck.Length - nextCard < contenders.Length)
            {
                random.Shuffle(deck);
                nextCard = 0;
            }

            var round = contenders.Select(seat => new DrawnCard(seat, deck[nextCard++])).ToArray();
            rounds.Add(Array.AsReadOnly(round));
            var highest = round.Max(draw => Rank(draw.Card));
            contenders = round.Where(draw => Rank(draw.Card) == highest).Select(draw => draw.Seat).ToArray();
        }

        return new OpeningDraw(contenders[0], rounds.AsReadOnly());
    }

    private static int Rank(Card card) => card.Rank == 1 ? 14 : card.Rank;
}
