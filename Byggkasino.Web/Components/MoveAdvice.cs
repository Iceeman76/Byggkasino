namespace Byggkasino.Web.Components;

internal sealed record MoveAdvice(Move Alternative, string Reason)
{
    public static MoveAdvice? Find(Game game, Move chosen)
    {
        var hand = game.Hand(game.CurrentPlayer);

        if (chosen.Kind is MoveKind.Capture)
        {
            var wholeTable = (1UL << game.Table.Count) - 1;

            if (chosen.Selection == wholeTable)
            {
                return null;
            }

            var sweep = hand.Select(card => new Move(card, MoveKind.Capture, wholeTable))
                .FirstOrDefault(move => game.MatchingMoves(move.Card, wholeTable).Contains(move));

            return sweep.Kind is MoveKind.Capture ? new MoveAdvice(sweep, "Du kan ta hela bordet och göra en tabbe.") : null;
        }

        double? chosenSweepRisk = null;
        var chosenBuild = BuildValue(game, hand, chosen);
        var bestBuild = game.MoveCandidates.Where(move => move.Kind is MoveKind.Build)
            .Where(move => chosen.Kind is not MoveKind.Build ||
                move.BuildValue == chosen.BuildValue && KeepsChosenCards(move))
            .Select(move => (Move: move, Value: BuildValue(game, hand, move)))
            .Where(candidate => candidate.Value.CompareTo(chosenBuild) > 0)
            .OrderByDescending(candidate => candidate.Value)
            .FirstOrDefault(candidate => IncreasesSweepRisk(candidate.Move) is false);

        if (bestBuild.Move.Kind is not MoveKind.Build)
        {
            return null;
        }

        var buildReason = bestBuild.Value.TablePoints > chosenBuild.TablePoints ? "Du kan få med ett värdekort i bygget."
            : bestBuild.Value.CoverPoints > chosenBuild.CoverPoints ? "Du kan bygga till ett värdekort på handen."
            : bestBuild.Value.TableSpades > chosenBuild.TableSpades ? "Du kan få med fler spader i bygget."
            : "Du kan täcka ett bygge med ett spaderkort på handen.";

        return new MoveAdvice(bestBuild.Move, buildReason);

        bool KeepsChosenCards(Move alternative) => alternative.Card == chosen.Card && (alternative.Selection & chosen.Selection) == chosen.Selection;

        bool IncreasesSweepRisk(Move alternative) => game.OpponentSweepRisk(alternative) > (chosenSweepRisk ??= game.OpponentSweepRisk(chosen));
    }

    private static (int TablePoints, int CoverPoints, int TableSpades, bool SpadeCover) BuildValue(Game game, IReadOnlyList<Card> hand, Move move)
    {
        if (move.Kind is not MoveKind.Build)
        {
            return default;
        }

        var tableCards = game.PreviewBuild(move).Cards.Where(card => card != move.Card).ToArray();
        var coverCards = hand.Where(card => card != move.Card && card.HandValue == move.BuildValue).ToArray();

        return (tableCards.Sum(card => card.Points), coverCards.Select(card => card.Points).DefaultIfEmpty().Max(), tableCards.Count(card => card.Suit is Suit.Spades), coverCards.Any(card => card.Suit is Suit.Spades));
    }
}
