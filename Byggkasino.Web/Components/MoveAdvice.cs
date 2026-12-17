using System.Numerics;

namespace Byggkasino.Web.Components;

internal sealed record MoveAdvice(Move Alternative, string Reason)
{
    public static MoveAdvice? Find(Game game, Move chosen)
    {
        var hand = game.Hand(game.CurrentPlayer);
        var wholeTable = (1UL << game.Table.Count) - 1;
        double? chosenSweepRisk = null;
        var sweeps = hand.Select(card => new Move(card, MoveKind.Capture, wholeTable))
            .Where(move => game.MatchingMoves(move.Card, wholeTable).Contains(move));
        var chosenCapture = CaptureValue(game, chosen, chosen.Card);
        var alreadyTakingTheRemainder = chosen.Kind is MoveKind.Capture && game.RemainingDeck == 0 &&
            Enumerable.Range(0, game.PlayerCount).Sum(player => game.Hand(player).Count) == 1;
        var onlySuggestSweeps = chosen.Kind is MoveKind.Build || alreadyTakingTheRemainder;
        var bestCapture = game.MoveCandidates.Where(move => move.Kind is MoveKind.Capture).Concat(sweeps).Distinct()
            .Where(move => move.Selection == wholeTable || onlySuggestSweeps is false && (chosen.Kind is not MoveKind.Capture || KeepsChosenCards(move)))
            .Select(move => (Move: move, Value: CaptureValue(game, move, chosen.Card)))
            .Where(candidate => candidate.Value.CompareTo(chosenCapture) > 0)
            .OrderByDescending(candidate => candidate.Value)
            .FirstOrDefault(candidate => IncreasesSweepRisk(candidate.Move) is false);

        if (bestCapture.Move.Kind is MoveKind.Capture)
        {
            var reason = bestCapture.Value.Sweep && chosenCapture.Sweep is false ? "Du kan ta hela bordet och göra en tabbe."
                : bestCapture.Value.Points > chosenCapture.Points ? "Du kan ta in fler värdekortspoäng."
                : "Du kan ta in fler spader.";

            return new MoveAdvice(bestCapture.Move, reason);
        }

        if (chosen.Kind is MoveKind.Capture)
        {
            return null;
        }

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

    private static (bool Sweep, int Points, int Spades) CaptureValue(Game game, Move move, Card chosenCard)
    {
        if (move.Kind is not MoveKind.Capture)
        {
            return default;
        }

        var cards = MoveRules.SelectedIndices(move.Selection).Select(index => game.Table[index])
            .Where(entry => entry.Owner != game.CurrentPlayer).SelectMany(entry => entry.Cards);

        if (move.Card == chosenCard)
        {
            cards = cards.Append(move.Card);
        }

        var captured = cards.ToArray();

        return (BitOperations.PopCount(move.Selection) == game.Table.Count, captured.Sum(card => card.Points), captured.Count(card => card.Suit is Suit.Spades));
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
