using System.Numerics;
using Byggkasino.Strategies;

namespace Byggkasino.Web.Components;

internal enum CoachGrade { Good, Fair, Poor, Forced }

internal sealed record CoachFeedback(CoachGrade Grade, CardText? Explanation, CardText? Alternative = null, bool AwaitingReply = false, string? Heading = null);

internal static class MoveCoach
{
    public static CoachFeedback Assess(Game game, Move move, Func<Move, CardText> describe, IEnumerable<TableEntry> buildsLeftByOpponents)
    {
        if (game.IsOnlyLegalMove(move))
        {
            return new CoachFeedback(CoachGrade.Forced, null, AwaitingReply: true);
        }

        var (played, best) = game.CompareMoves(new WeightedStrategy(PlayerStrategies.OptimizedFor(game.PlayerCount)), move);
        var riskier = (played.SweepRisk is 1 && best.SweepRisk < 1) || played.SweepRisk - best.SweepRisk >= 0.15;

        if (riskier is false && PraiseValueBuild(game, move, best.Move) is { } buildFeedback)
        {
            return buildFeedback;
        }

        if (riskier is false && CanSaveBuildForLillan(game, move, best.Move))
        {
            return new CoachFeedback(CoachGrade.Good,
                "Du tog in kort nu och har kvar Lillan till ditt bygge på 15. Med bordet som det ligger behöver motståndaren både ett ess och Storan på handen för att höja bygget.",
                Heading: "Rimligt att vänta.");
        }

        if (riskier is false && CanWaitWithBuild(game, played, best, buildsLeftByOpponents))
        {
            return new CoachFeedback(CoachGrade.Good,
                $"Bygget fick ligga kvar förra varvet. Du har kvar {best.Move.Card} som täcker det, så det är rimligt att vänta. Någon kan fortfarande ta eller höja bygget.",
                Heading: "Rimligt att vänta.");
        }

        var playedCards = CapturedCards(game, move);
        var bestCards = CapturedCards(game, best.Move);
        var gap = best.Score - played.Score;

        if (EquivalentCaptures(game, played, best, playedCards, bestCards))
        {
            return new CoachFeedback(CoachGrade.Good,
                $"Med {best.Move.Card} hade du fått lika många kort, spader och värdekortspoäng direkt.",
                Heading: "Likvärdigt drag.");
        }

        if (gap <= 0.15)
        {
            return new CoachFeedback(CoachGrade.Good, Praise(game, played, playedCards));
        }

        var grade = gap >= 1 ? CoachGrade.Poor : CoachGrade.Fair;
        var reason = riskier ? "Det där kunde ha blivit en tabbe. Det fanns ett säkrare drag." : Compare(game, played, best, playedCards, bestCards);

        return new CoachFeedback(grade, reason, describe(best.Move), AwaitingReply: riskier);
    }

    private static CoachFeedback? PraiseValueBuild(Game game, Move played, Move suggested)
    {
        if (played is not { Kind: MoveKind.Build, BuildValue: 15 or 16 }
            || (played != suggested && (suggested.Kind is not MoveKind.Capture || ClearsTable(game, suggested) || CapturedCards(game, suggested).Any(card => card.Points > 0))))
        {
            return null;
        }

        var build = game.PreviewBuild(played);
        var leavesAnAce = game.Table.Any(entry => entry is { IsBuild: false, Value: 1 } && build.Cards.Contains(entry.Cards[0]) is false);

        if (build.Value is 15 && leavesAnAce)
        {
            return null;
        }

        var cover = game.Hand(game.CurrentPlayer).Single(card => card.HandValue == build.Value && card != played.Card);
        var explanation = build.Value is 15
            ? (CardText)$"Du bygger till 15 och har kvar {cover} (Lillan) att ta in det med. Motståndaren behöver ett ess och Storan för att höja bygget."
            : (CardText)$"Du bygger till 16 och har kvar {cover} (Storan) att ta in det med. Bygget kan inte höjas.";

        return new CoachFeedback(CoachGrade.Good, explanation, Heading: "Bra bygge!");
    }

    private static bool CanSaveBuildForLillan(Game game, Move played, Move suggested)
    {
        if (played.Kind is not MoveKind.Capture || suggested is not { Kind: MoveKind.Capture, Card: { Suit: Suit.Spades, Rank: 2 } }
            || BitOperations.IsPow2(suggested.Selection) is false || (played.Selection & suggested.Selection) is not 0 || ClearsTable(game, suggested))
        {
            return false;
        }

        var build = game.Table[BitOperations.TrailingZeroCount(suggested.Selection)];
        var leavesAnAce = game.Table.Where((_, index) => (played.Selection & (1UL << index)) is 0)
            .Any(entry => entry is { IsBuild: false, Value: 1 });

        return build is { Parts: 1, Value: 15 } && build.Owner == game.CurrentPlayer && leavesAnAce is false;
    }

    private static bool EquivalentCaptures(Game game, WeightedStrategy.MoveEvaluation played, WeightedStrategy.MoveEvaluation best, Card[] playedCards, Card[] bestCards) =>
        played.Move != best.Move && played.Move.Kind is MoveKind.Capture && best.Move.Kind is MoveKind.Capture
        && playedCards.Length == bestCards.Length
        && playedCards.Count(card => card.Suit is Suit.Spades) == bestCards.Count(card => card.Suit is Suit.Spades)
        && playedCards.Sum(card => card.Points) == bestCards.Sum(card => card.Points)
        && ClearsTable(game, played.Move) == ClearsTable(game, best.Move)
        && Math.Abs(played.SweepRisk - best.SweepRisk) < 0.000001;

    private static bool CanWaitWithBuild(Game game, WeightedStrategy.MoveEvaluation played, WeightedStrategy.MoveEvaluation best, IEnumerable<TableEntry> buildsLeftByOpponents)
    {
        if (played.Move is not { Kind: MoveKind.Trail, Card.Points: 0 } || best.Move.Kind is not MoveKind.Capture || ClearsTable(game, best.Move))
        {
            return false;
        }

        var builds = MoveRules.SelectedIndices(best.Move.Selection).Select(index => game.Table[index]);

        return builds.All(entry => entry.Value == best.Move.Card.HandValue && entry.Value + played.Move.Card.Rank > 16 && buildsLeftByOpponents.Contains(entry));
    }

    public static CoachFeedback AfterPlay(CoachFeedback feedback, TurnResult result)
    {
        if (feedback.Grade is not CoachGrade.Forced)
        {
            return feedback;
        }

        if (result.Move is { Kind: MoveKind.Trail, Card: { Points: > 0 } card })
        {
            var heading = card.Rank switch { 1 => "Synd på esset!", 2 => "Synd på lillan!", _ => "Synd på storan!" };

            return feedback with { Heading = heading, Explanation = $"Det fanns ingen fångst med {card}. Sånt händer ibland." };
        }

        if (result.Move.Kind is not MoveKind.Capture)
        {
            return feedback;
        }

        if (result.SweepCancelled)
        {
            return new CoachFeedback(CoachGrade.Good, "Ditt enda möjliga drag tömde bordet. En tabbe per spelare kvittades.", Heading: "Tabbarna kvittades!");
        }

        if (result.Sweep)
        {
            return new CoachFeedback(CoachGrade.Good, "Ditt enda möjliga drag tömde bordet och gav dig en tabbe.", Heading: "Snygg tabbe!");
        }

        var points = result.Cards.Sum(card => card.Points);
        var explanation = points > 0
            ? $"Ditt enda möjliga drag gav dig {points} poäng i värdekort."
            : $"Ditt enda möjliga drag tog in {result.Cards.Count} kort.";

        return feedback with { Heading = "Fångst!", Explanation = explanation };
    }

    public static CoachFeedback AfterReply(CoachFeedback feedback, TurnResult result, string player)
    {
        feedback = feedback with { AwaitingReply = false };

        if (result.Sweep is false)
        {
            return feedback;
        }

        var cancelled = result.SweepCancelled ? " En tabbe per spelare kvittades." : "";

        if (feedback.Grade is CoachGrade.Forced)
        {
            return feedback with { Heading = "Aj då!", Explanation = $"{player} tog en tabbe. Du hade inget annat drag. Sånt händer ibland.{cancelled}" };
        }

        return feedback with { Explanation = $"Det blev tabbe.{cancelled} Det fanns ett säkrare drag." };
    }

    private static CardText Praise(Game game, WeightedStrategy.MoveEvaluation played, Card[] cards)
    {
        var points = cards.Sum(card => card.Points);

        return played.Move.Kind switch
        {
            MoveKind.Capture when ClearsTable(game, played.Move) => "Du tömde bordet och tog en tabbe.",
            MoveKind.Capture when points > 0 => $"Du säkrade {points} poäng i värdekort med fångsten.",
            MoveKind.Capture => $"Du tog in {cards.Length} kort och kom närmare poängen för flest kort.",
            MoveKind.Build => $"Du byggde till {played.Move.BuildValue} och har täckning kvar på handen för att ta in bygget.",
            _ when played.SweepRisk is 0 => "Du sparade resten av handen och lämnade inget läge för en direkt tabbe.",
            _ => (CardText)$"Du sparade resten av handen genom att lägga ut {played.Move.Card}. Det var ett av de starkaste dragen i det här läget."
        };
    }

    private static CardText Compare(Game game, WeightedStrategy.MoveEvaluation played, WeightedStrategy.MoveEvaluation best, Card[] playedCards, Card[] bestCards)
    {
        var additionalPoints = bestCards.Sum(card => card.Points) - playedCards.Sum(card => card.Points);
        var additionalSpades = bestCards.Count(card => card.Suit is Suit.Spades) - playedCards.Count(card => card.Suit is Suit.Spades);

        return (best.Move.Kind, played.Move.Kind) switch
        {
            _ when ClearsTable(game, best.Move) && ClearsTable(game, played.Move) is false => "Du hade kunnat tömma hela bordet och ta en tabbe.",
            _ when additionalPoints > 0 => $"Det andra draget hade säkrat {additionalPoints} fler poäng i värdekort direkt.",
            _ when additionalSpades > 0 => $"Det andra draget hade gett dig {additionalSpades} fler spader och stärkt chansen till spaderpoängen.",
            _ when bestCards.Length > playedCards.Length => $"Du kunde ha säkrat {bestCards.Length - playedCards.Length} fler kort och kommit närmare poängen för flest kort.",
            (_, MoveKind.Build) when played.Exposure > best.Exposure => "Bygget lämnade fler kort som motståndarna kan ta innan du hinner använda ditt täckkort.",
            (_, MoveKind.Trail) when played.Exposure > best.Exposure => "Kortet du lade ut var lättare för motståndarna att ta in, antingen ensamt eller tillsammans med andra kort.",
            _ when played.Retention > best.Retention => (CardText)$"Med det andra draget hade du kunnat behålla {played.Move.Card} på handen för en senare fångst.",
            (MoveKind.Build, _) => $"Med ett bygge till {best.Move.BuildValue} hade du kunnat samla kort på bordet för en senare fångst.",
            _ when played.SweepRisk > best.SweepRisk => "Med det andra draget hade nästa spelare haft mindre chans att ta en tabbe.",
            _ => "Utifrån de synliga korten gav det andra draget en bättre balans mellan vad du kunde ta in och vad du lämnade åt motståndarna."
        };
    }

    private static bool ClearsTable(Game game, Move move) => move.Kind is MoveKind.Capture && BitOperations.PopCount(move.Selection) == game.Table.Count;

    private static Card[] CapturedCards(Game game, Move move) => move.Kind is MoveKind.Capture
        ? MoveRules.SelectedIndices(move.Selection).SelectMany(index => game.Table[index].Cards).Append(move.Card).ToArray()
        : [];
}
