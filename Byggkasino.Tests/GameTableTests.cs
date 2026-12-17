using AngleSharp.Dom;
using Bunit;
using Byggkasino.Strategies;
using Byggkasino.Training;
using Byggkasino.Web.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace Byggkasino.Tests;

public sealed class GameTableTests
{
    [Test]
    public async Task OpeningDrawShowsTheCardsBeforeTheHighestCardDeals()
    {
        using var context = CreateContext(new Random(0), playerCount => OpeningDraw.Draw(playerCount, new Random(2)));
        var table = context.Render<GameTable>();

        table.Find("button.start-button").Click();

        Assert.That(table.FindAll(".opening-card .playing-card").Select(card => card.GetAttribute("title")), Is.EqualTo(new[] { "Spader 2", "Ruter 9" }));
        Assert.That(table.Find(".opening-draw [role='status']").TextContent, Is.EqualTo("Dator 1 ger första given."));
        Assert.That(table.FindAll(".active-table"), Is.Empty);

        await table.Find("button.deal-button").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Giv 1. Dator 1 delar ut."));
        Assert.That(table.Find(".score-row.active").TextContent, Does.Contain("Du"));
        Assert.That(table.FindAll(".hand-zone .playing-card"), Has.Count.EqualTo(4));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task HumanSweepPlaysTheFanfareOnlyWhenSoundIsOn(bool sound)
    {
        using var context = CreateContext(new Random(0));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());

        if (sound is false)
        {
            await table.Find(".icon-button").ClickAsync(new MouseEventArgs());
        }

        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label^='Hjärter E,']").Click();

        var boardCount = table.FindAll(".board > .playing-card").Count;

        for (var index = 0; index < boardCount; index++)
        {
            table.FindAll(".board > .playing-card")[index].Click();
        }

        await table.Find(".action-panel .game-actions .primary").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Tabbe!"));
        Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == "byggkasino.sweep"), Is.EqualTo(sound ? 1 : 0));
        Assert.That(context.JSInterop.Invocations.Any(call => call.Identifier == "byggkasino.play" && call.Arguments[0] is true), Is.False);
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task OptionalMoveHelpWarnsAboutAMissedSweepBeforePlaying(bool enableHelp, bool followAdvice)
    {
        using var context = CreateContext(new Random(0));
        var table = context.Render<GameTable>();
        var checkbox = table.Find("#move-help");
        Assert.That(checkbox.HasAttribute("checked"), Is.False);

        if (enableHelp)
        {
            checkbox.Change(true);
        }

        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label^='Hjärter E,']").Click();
        await table.Find(".trail-button").ClickAsync(new MouseEventArgs());

        if (enableHelp)
        {
            Assert.That(table.Find(".has-move-warning").TextContent, Does.Contain("göra en tabbe"));
            Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(4));
            var choice = followAdvice ? ".play-advice" : ".keep-move";
            await table.Find(choice).ClickAsync(new MouseEventArgs());
        }

        var history = table.Find(".history-list").TextContent;
        Assert.That(history, Does.Contain(followAdvice ? "Du tog in" : "Du lade ut E♥"));
        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
    }

    [TestCase(true, "fler värdekortspoäng")]
    [TestCase(false, "bygga till ett värdekort på handen")]
    public async Task MoveHelpExplainsAMissedValueCardOpportunity(bool capture, string reason)
    {
        var seed = Enumerable.Range(0, 1000).First(seed =>
        {
            var game = new Game(2, 1, new Random(seed));
            var captures = game.MoveCandidates.Where(move => move.Kind is MoveKind.Capture).ToArray();

            if (capture)
            {
                var firstCard = game.Hand(0).OrderBy(card => card.HandValue).ThenBy(card => card.Suit).First();
                var trailRisk = game.OpponentSweepRisk(new Move(firstCard, MoveKind.Trail));

                return captures.All(move => move.Selection is not 0b1111) && captures.Any(move =>
                    game.OpponentSweepRisk(move) <= trailRisk &&
                    MoveRules.SelectedIndices(move.Selection).Any(index => game.Table[index].Cards[0].Points > 0));
            }

            return captures.Length == 0 && game.Table.All(entry => entry.Cards[0].Points == 0) &&
                   game.MoveCandidates.Any(move => move.Kind is MoveKind.Build && move.BuildValue >= 14);
        });
        var openingCard = new OpeningDraw.DrawnCard(1, new Card(Suit.Clubs, 1));
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[openingCard, new OpeningDraw.DrawnCard(0, new Card(Suit.Clubs, 2))]]));
        var table = context.Render<GameTable>();
        table.Find("#move-help").Change(true);
        await StartPlayingAsync(table);
        var handCard = table.Find(".hand-zone button");
        var suit = int.Parse(handCard.GetAttribute("data-card-suit")!);
        var rank = int.Parse(handCard.GetAttribute("data-card-rank")!);

        await table.Instance.LayOutDroppedCard(suit, rank, 20, 20);

        Assert.That(table.Find(".has-move-warning").TextContent, Does.Contain(reason));
        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(4));
    }

    [Test]
    public async Task MoveHelpDoesNotSuggestAddingABuildThatAlreadyJoinsAutomatically()
    {
        Card[] opening =
        [
            new(Suit.Clubs, 3), new(Suit.Clubs, 10), new(Suit.Clubs, 4), new(Suit.Hearts, 12),
            new(Suit.Diamonds, 9), new(Suit.Clubs, 5), new(Suit.Spades, 2), new(Suit.Hearts, 7),
            new(Suit.Spades, 12), new(Suit.Hearts, 8), new(Suit.Diamonds, 11), new(Suit.Hearts, 1)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#strategy-1").Change("Direkt");
        table.Find("#move-help").Change(true);
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Klöver 3']").Click();
        table.Find(".board [aria-label='Ruter Kn']").Click();
        table.Find(".board [aria-label='Hjärter E']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 15").ClickAsync(new MouseEventArgs());

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label='Klöver 10']"), table.Find(".board [aria-label='Klöver 5']"));

        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
        Assert.That(table.Find(".board .build-card .build-value").TextContent, Is.EqualTo("2 × 15"));
        Assert.That(table.FindAll(".board .build-card .playing-card"), Has.Count.EqualTo(5));
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task MoveHelpKeepsTheLillanBuildThroughoutTheKingPlay(bool buildToKing, bool captureKings)
    {
        var four = new Card(Suit.Spades, 4);
        var lillan = new Card(Suit.Spades, 2);
        Card[] opening =
        [
            new(Suit.Diamonds, 7), new(Suit.Diamonds, 8), four, new(Suit.Hearts, 13),
            new(Suit.Clubs, 13), new(Suit.Diamonds, 4), new(Suit.Spades, 8), new(Suit.Clubs, 1),
            new(Suit.Diamonds, 1), lillan, new(Suit.Clubs, 11), new(Suit.Hearts, 7)
        ];
        var gameRandom = new OpeningDeckRandom(opening);
        var game = new Game(2, 0, gameRandom);
        game.Play(game.ChooseMove(PlayerStrategies.Create("Direkt", 2, null), gameRandom));
        var build = new Move(four, MoveKind.Build, 0b100, 15);
        var capture = new Move(lillan, MoveKind.Capture, 0b110);
        Assert.That(game.MoveCandidates, Does.Contain(build).And.Contain(capture));
        Assert.That(game.OpponentSweepRisk(build), Is.Zero);
        Assert.That(game.OpponentSweepRisk(capture), Is.GreaterThan(0));

        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(0, [[new(0, new Card(Suit.Clubs, 1)), new(1, new Card(Suit.Clubs, 2))]]));
        var table = context.Render<GameTable>();
        table.Find("#strategy-1").Change("Direkt");
        table.Find("#move-help").Change(true);
        await StartPlayingAsync(table);
        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label='Spader 4']"), table.Find(".board [aria-label='Klöver Kn']"));

        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 15 med Kn♣ 4♠"));
        Assert.That(table.FindAll(".hand-zone [aria-label^='Spader 2,']"), Has.Count.EqualTo(1));

        if (buildToKing is false)
        {
            return;
        }

        table.Find(".hand-zone [aria-label^='Ruter E,']").Click();
        table.Find(".board [aria-label='Klöver K']").Click();
        table.Find(".board [aria-label='Ruter 4']").Click();
        table.Find(".board [aria-label='Ruter 8']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 2 × 13").ClickAsync(new MouseEventArgs());

        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 2 × 13"));
        Assert.That(table.FindAll(".hand-zone [aria-label^='Spader 2,']"), Has.Count.EqualTo(1));

        if (captureKings is false)
        {
            return;
        }

        Assert.That(table.Find(".board [aria-label='Spader 8']"), Is.Not.Null);
        table.Find(".hand-zone [aria-label='Hjärter K']").Click();
        table.FindAll(".board .build-card").Single(pile => pile.TextContent.Contains("2 × 13")).Click();
        await table.FindAll(".action-panel .primary").Single(button => button.TextContent == "Ta in").ClickAsync(new MouseEventArgs());

        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("med K♥"));
        Assert.That(table.FindAll(".hand-zone [aria-label^='Spader 2,']"), Has.Count.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MoveHelpSuggestsAddingStoranToACaptureWithTheSameHandCard(bool playsTen)
    {
        Card[] opening =
        [
            new(Suit.Hearts, 13), new(Suit.Clubs, 10), new(Suit.Hearts, 8), new(Suit.Hearts, 2),
            new(Suit.Clubs, 13), new(Suit.Hearts, 10), new(Suit.Hearts, 5), new(Suit.Clubs, 7),
            new(Suit.Diamonds, 5), new(Suit.Hearts, 7), new(Suit.Diamonds, 10), new(Suit.Diamonds, 8)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#move-help").Change(true);
        await StartPlayingAsync(table);
        table.Find(playsTen ? ".hand-zone [aria-label='Klöver 10']" : ".hand-zone [aria-label='Hjärter K']").Click();
        table.Find(playsTen ? ".board [aria-label='Hjärter 10']" : ".board [aria-label='Klöver K']").Click();
        await table.FindAll(".action-panel .primary").Single(button => button.TextContent == "Ta in").ClickAsync(new MouseEventArgs());

        if (playsTen)
        {
            Assert.That(table.Find(".has-move-warning").TextContent, Does.Contain("Ta in 10♥ 10♦ med 10♣"));
        }
        else
        {
            Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
            Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du tog in K♣ med K♥"));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MoveHelpOnlySuggestsAFallbackCaptureForAChosenBuildWhenItIsASweep(bool sweepAvailable)
    {
        Card[] opening =
        [
            new(Suit.Clubs, 7), new(Suit.Hearts, 13), new(Suit.Hearts, 8), new(Suit.Hearts, 2),
            new(Suit.Diamonds, 6), sweepAvailable ? new(Suit.Hearts, 7) : new(Suit.Diamonds, 10),
            new(Suit.Clubs, 10), new(Suit.Hearts, 5), new(Suit.Clubs, 1), new(Suit.Clubs, 8),
            sweepAvailable ? new(Suit.Diamonds, 4) : new(Suit.Clubs, 2), new(Suit.Hearts, 9)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#move-help").Change(true);
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Klöver 7']").Click();
        table.Find(".board [aria-label='Ruter 6']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 13").ClickAsync(new MouseEventArgs());

        if (sweepAvailable)
        {
            Assert.That(table.Find(".has-move-warning").TextContent, Does.Contain("göra en tabbe"));
        }
        else
        {
            Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
            Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 13"));
        }
    }

    [Test]
    public async Task MoveHelpDoesNotReplaceAChosenDoubleFiveWithACaptureOfTheSameFive()
    {
        var five = new Card(Suit.Spades, 5);
        var (seed, selection) = Enumerable.Range(0, 10000).Select(seed =>
        {
            var game = new Game(2, 1, new Random(seed));
            var selection = game.MoveCandidates.Where(move => move is { Kind: MoveKind.Build, BuildValue: 5 } && move.Card == five)
                .Select(move => move.Selection).FirstOrDefault(entries => System.Numerics.BitOperations.IsPow2(entries) && game.Table[MoveRules.SelectedIndices(entries).Single()].Value == 5);
            var capture = new Move(five, MoveKind.Capture, selection);
            var build = new Move(five, MoveKind.Build, selection, 5);
            var suitable = selection is not 0 && game.Table.SelectMany(entry => entry.Cards).Concat(game.Hand(0)).All(card => card == five || card is { Points: 0, Suit: not Suit.Spades }) &&
                game.OpponentSweepRisk(capture) <= game.OpponentSweepRisk(build) &&
                game.MoveCandidates.All(move => move switch
                {
                    { Kind: MoveKind.Capture } => move.Selection is not 0b1111,
                    { Kind: MoveKind.Build, BuildValue: 5 } => move.Selection == selection,
                    _ => true
                });

            return (seed, selection, suitable);
        }).Where(candidate => candidate.suitable).Select(candidate => (candidate.seed, candidate.selection)).First();
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#move-help").Change(true);
        await StartPlayingAsync(table);
        var boardIndex = MoveRules.SelectedIndices(selection).Single();
        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label='Spader 5']"), table.Find($".board [data-board-entry='{boardIndex}']"));

        var choices = table.FindAll(".action-panel .game-actions .button");
        Assert.That(choices.Select(button => button.TextContent), Does.Contain("Ta in").And.Contain("Bygg till 2 × 5"));
        await choices.Single(button => button.TextContent == "Bygg till 2 × 5").ClickAsync(new MouseEventArgs());

        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 2 × 5"));
    }

    [Test]
    public async Task MoveHelpDoesNotSuggestAValueCardCaptureThatIncreasesSweepRisk()
    {
        var (seed, card) = Enumerable.Range(0, 1000).Select(seed =>
        {
            var game = new Game(2, 1, new Random(seed));
            var card = game.Hand(0).FirstOrDefault(card => card.Points == 0 && card.Suit is not Suit.Spades);
            var captures = game.MoveCandidates.Where(move => move.Kind is MoveKind.Capture).ToArray();
            var riskyValueCardCapture = card.Rank is not 0 && captures.Length > 0 && captures.All(move => move.Selection is not 0b1111 &&
                game.OpponentSweepRisk(move) > game.OpponentSweepRisk(new Move(card, MoveKind.Trail))) && captures.Any(move =>
                MoveRules.SelectedIndices(move.Selection).Any(index => game.Table[index].Cards[0].Points > 0));

            return (seed, card, Suitable: riskyValueCardCapture && game.MoveCandidates.All(move => move.Kind is not MoveKind.Build));
        }).Where(candidate => candidate.Suitable).Select(candidate => (candidate.seed, candidate.card)).First();
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#move-help").Change(true);
        await StartPlayingAsync(table);

        await table.Instance.LayOutDroppedCard((int)card.Suit, card.Rank, 20, 20);

        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Does.Contain($"Du lade ut {card}"));
    }

    [Test]
    public async Task MoveHelpLetsThePlayerKeepTheAceCoveringTheirOwnBuild()
    {
        var (seed, buildMove, boardIndex, trail) = FindAceCoverWithKingLeftOver();
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#strategy-1").Change("Direkt");
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        table.Find($".hand-zone button[data-card-suit='{(int)buildMove.Card.Suit}'][data-card-rank='1']").Click();
        table.Find($".board button[data-board-entry='{boardIndex}']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 14").ClickAsync(new MouseEventArgs());
        table.Find("#move-help").Change(true);

        await table.Instance.LayOutDroppedCard((int)trail.Suit, trail.Rank, 20, 20);

        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Does.Contain($"Du lade ut {trail}"));
    }

    private static (int Seed, Move Build, int BoardIndex, Card Trail) FindAceCoverWithKingLeftOver()
    {
        var opponent = PlayerStrategies.Create("Direkt", 2, null);

        for (var seed = 0; seed < 100_000; seed++)
        {
            var random = new Random(seed);
            var game = new Game(2, 1, random);
            var hand = game.Hand(0);

            if (hand.Count(card => card.Rank == 1) != 2)
            {
                continue;
            }

            var build = game.MoveCandidates.FirstOrDefault(move => move is { Kind: MoveKind.Build, Card.Rank: 1, BuildValue: 14 } && System.Numerics.BitOperations.IsPow2(move.Selection));

            if (build.Kind is not MoveKind.Build)
            {
                continue;
            }

            var boardIndex = MoveRules.SelectedIndices(build.Selection).Single();
            game.Play(build);
            game.Play(game.ChooseMove(opponent, random));

            if (game.Table.Count != 2 || game.Table.Any(entry => entry is { Owner: 0, Value: 14 }) is false ||
                game.Table.Any(entry => entry is { IsBuild: false, Value: 13 }) is false)
            {
                continue;
            }

            var trail = game.MoveCandidates.FirstOrDefault(move => move.Kind is MoveKind.Trail && move.Card.Points == 0);
            var capture = game.MoveCandidates.FirstOrDefault(move => move.Kind is MoveKind.Capture && move.Card.Rank == 1);

            if (trail.Card.Rank is not 0 && capture.Kind is MoveKind.Capture && game.OpponentSweepRisk(capture) > game.OpponentSweepRisk(trail) &&
                game.MoveCandidates.All(move => move.Kind is not MoveKind.Build && (move.Kind is not MoveKind.Capture || move == capture)))
            {
                return (seed, build, boardIndex, trail.Card);
            }
        }

        throw new InvalidOperationException("No deal leaves an ace build and a loose king.");
    }

    [Test]
    public async Task ComputerSweepAlsoPlaysTheFanfare()
    {
        using var context = CreateContext(new Random(70));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Tabbe!"));
        Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == "byggkasino.sweep"), Is.EqualTo(1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task StartingTheFirstDealPlaysTheShuffleOnlyWhenSoundIsOn(bool sound)
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();

        if (sound is false)
        {
            await table.Find(".icon-button").ClickAsync(new MouseEventArgs());
        }

        await StartPlayingAsync(table);

        Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == "byggkasino.shuffle"), Is.EqualTo(sound ? 1 : 0));
        Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == "byggkasino.deal"), Is.EqualTo(1));
        Assert.That(table.Find(".active-table").HasAttribute("data-dealing"), Is.False);
    }

    [Test]
    public async Task DrawingTheNextHandDealsAgainWithoutShuffling()
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);

        for (var index = 0; index < 4; index++)
        {
            var card = table.Find(".hand-zone button");
            card.Click();
            await table.Find(".trail-button").ClickAsync(new MouseEventArgs());
        }

        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(4));
        Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == "byggkasino.deal"), Is.EqualTo(2));
        Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == "byggkasino.shuffle"), Is.EqualTo(1));
    }

    [Test]
    public async Task AllStrategyWeightsCanBeEditedAndSavedForTheTable()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#card-weight").Change("0.25");
        lab.Find("#spade-weight").Change("1.5");
        lab.Find("#special-weight").Change("2.5");
        lab.Find("#sweep-weight").Change("3");
        lab.Find("#build-weight").Change("4");
        lab.Find("#risk-weight").Change("5");
        lab.Find("#retain-weight").Change("6");
        lab.Find("#endgame-weight").Change("7");
        lab.Find("#opponent-sweep").Change("11");
        var save = lab.FindAll(".parameter-actions button").Single(button => button.TextContent == "Använd vid spelbordet");
        await save.ClickAsync(new MouseEventArgs());

        var invocation = context.JSInterop.Invocations.Single(call => call.Identifier == "byggkasino.save");
        Assert.That(invocation.Arguments[0], Is.EqualTo("trained"));
        var saved = StrategyFile.Read((string)invocation.Arguments[1]!);
        var expected = new StrategyParameters(0.25, 1.5, 2.5, 3, 4, 5, 6, 7) { OpponentSweep = 11 };
        Assert.That(saved, Is.EqualTo(expected));
    }

    [Test]
    public async Task StrategyCanBeNamedAndSelectedAtTheGameTable()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#strategy-name").Change("  Spaderjakt  ");
        await lab.FindAll(".parameter-actions button").Single(button => button.TextContent == "Exportera JSON").ClickAsync(new MouseEventArgs());
        var save = lab.FindAll(".parameter-actions button").Single(button => button.TextContent == "Använd vid spelbordet");
        Assert.That(save.HasAttribute("disabled"), Is.False);
        await save.ClickAsync(new MouseEventArgs());

        var invocation = context.JSInterop.Invocations.Single(call => call.Identifier == "byggkasino.save");
        var json = (string)invocation.Arguments[1]!;
        Assert.That(context.JSInterop.Invocations.Single(call => call.Identifier == "byggkasino.download").Arguments[1], Is.EqualTo(json));
        Assert.That(StrategyFile.Read(json), Is.EqualTo(PlayerStrategies.OptimizedFor(2) with { Name = "Spaderjakt" }));
        context.JSInterop.Setup<string?>("byggkasino.get", "trained").SetResult(json);
        var table = context.Render<GameTable>();
        var strategy = table.Find("#strategy-1 option[value='Tränad']");
        Assert.That(strategy.TextContent, Is.EqualTo("Spaderjakt"));
        table.Find("#strategy-1").Change("Tränad");
        Assert.That(table.Find(".score-list").TextContent, Does.Contain("Spaderjakt"));
    }

    [Test]
    public void PreviouslySavedStrategyWithoutANameStillAppearsAsTrained()
    {
        using var context = CreateContext();
        var json = StrategyFile.Write(PlayerStrategies.OptimizedFor(2));
        context.JSInterop.Setup<string?>("byggkasino.get", "trained").SetResult(json);
        var table = context.Render<GameTable>();

        Assert.That(table.Find("#strategy-1 option[value='Tränad']").TextContent, Is.EqualTo("Tränad"));
    }

    [Test]
    public async Task StrategyLabKeepsTheActualStartingWeightsBesideTheTrainedWeights()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#training-players").Change("3");
        lab.Find("#training-deals").Change("4");
        lab.Find("#training-seed").Change("202");
        lab.Find("#training-generations").Change("1");
        lab.Find("#card-weight").Change("12");
        Assert.That(lab.FindAll(".before-weight"), Is.Empty);

        await lab.FindAll(".lab-actions button").Single(button => button.TextContent == "Träna strategi").ClickAsync(new MouseEventArgs());

        Assert.That(lab.Find(".parameter-list thead").TextContent, Does.Contain("Före träning").And.Contain("Aktuellt"));
        var numbers = new System.Globalization.NumberFormatInfo { NumberDecimalSeparator = "," };
        var startingWeights = PlayerStrategies.OptimizedFor(3).Values().Select(value => value.ToString("R", numbers));
        Assert.That(lab.FindAll(".before-weight").Select(cell => cell.GetAttribute("title")), Is.EqualTo(startingWeights));
        var trained = new GeneticOptimizer(3, 4, 202).Step().Parameters.Values();
        Assert.That(lab.FindAll(".parameter-list input").Select(input => double.Parse(input.GetAttribute("value")!, System.Globalization.CultureInfo.InvariantCulture)), Is.EqualTo(trained));

        lab.Find("#training-players").Change("4");
        lab.Find("#card-weight").Change("11.5");

        Assert.That(lab.FindAll(".before-weight").Select(cell => cell.GetAttribute("title")), Is.EqualTo(startingWeights));
        Assert.That(lab.Find(".parameter-list").ParentElement!.TextContent, Does.Contain("Optimerad för 3 spelare"));
        Assert.That(lab.Find("#card-weight").GetAttribute("value"), Is.EqualTo("11.5"));
    }

    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void TheScoreboardAlwaysShowsTheSixteenPointTarget(int playerCount)
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        table.Find("#player-count").Change(playerCount.ToString());

        Assert.That(table.Find(".sidebar-subtitle").TextContent, Is.EqualTo("Först till 16 poäng"));
        Assert.That(table.FindAll("#match-mode"), Is.Empty);
        Assert.That(table.FindAll(".score-row"), Has.Count.EqualTo(playerCount));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task StrategyLabSimulatesAllSelectedStrategiesInTheSameTournament(bool requireCompleteCapture)
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        var checkbox = lab.Find("#lab-complete-capture");
        Assert.That(checkbox.HasAttribute("checked"), Is.False);

        if (requireCompleteCapture)
        {
            checkbox.Change(true);
        }

        lab.Find(".strategy-choices input[value='Direkt']").Change(true);
        lab.Find(".strategy-choices input[value='Slump']").Change(true);
        lab.Find("#simulation-matches").Change("1");
        lab.Find("#simulation-seed").Change("615");

        await lab.Find("#simulate").ClickAsync(new MouseEventArgs());

        Assert.That(lab.FindAll(".strategy-tournament tbody th").Select(cell => cell.TextContent), Is.EquivalentTo(new[] { "Optimerad", "Taktisk", "Direkt", "Slump" }));
        Assert.That(lab.Find(".strategy-tournament").TextContent, Does.Contain("Slumpfrö 615").And.Contain("Klart."));
        Assert.That(lab.Find(".strategy-tournament").TextContent, Does.Contain(requireCompleteCapture ? "Alla möjliga grupper vid fångst" : "Valfria grupper vid fångst"));
    }

    [Test]
    public async Task OnlyOneHumanCanPlayAndCanLayOutTheSelectedCard()
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        Assert.That(table.FindAll("#human-count option").Select(option => option.GetAttribute("value")), Is.EqualTo(new[] { "0", "1" }));
        await StartPlayingAsync(table);
        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(4));
        table.Find(".hand-zone button").Click();
        await table.Find(".trail-button").ClickAsync(new MouseEventArgs());

        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(3));
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du lade ut"));
        Assert.That(context.JSInterop.Invocations.Count(invocation => invocation.Identifier == "byggkasino.play"), Is.GreaterThanOrEqualTo(1));
    }

    [Test]
    public async Task MovingALooseBoardCardKeepsTheSameTurnAndCards()
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);
        var boardCards = table.FindAll(".board > .playing-card").Select(card => card.GetAttribute("aria-label")).ToArray();
        var cardToMove = table.Find(".board > .playing-card");
        var index = int.Parse(cardToMove.GetAttribute("data-board-entry")!);
        var history = table.Find(".history-list").TextContent;

        Assert.That(cardToMove.GetAttribute("draggable"), Is.EqualTo("true"));
        await table.Instance.MoveBoardEntry(index, 162, 103);
        await table.Instance.MoveBoardEntry(index, 245, 164);

        var movedCard = table.Find(".board > .playing-card[data-board-x='245'][data-board-y='164']");
        Assert.That(movedCard.GetAttribute("aria-label"), Is.EqualTo(boardCards[0]));
        Assert.That(table.FindAll(".board > .playing-card").Select(card => card.GetAttribute("aria-label")), Is.EquivalentTo(boardCards));
        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(4));
        Assert.That(table.Find(".history-list").TextContent, Is.EqualTo(history));
    }

    [Test]
    public async Task ACardDroppedOnTheBoardKeepsItsPositionWhenItBecomesABuild()
    {
        using var context = CreateContext(new Random(19));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);

        var dragged = table.Find(".hand-zone [aria-label='Ruter 8']");
        Assert.That(dragged.HasAttribute("data-can-lay-out"), Is.True);
        Assert.That(dragged.GetAttribute("data-card-suit"), Is.EqualTo(((int)Suit.Diamonds).ToString()));
        Assert.That(dragged.GetAttribute("data-card-rank"), Is.EqualTo("8"));
        await dragged.DragStartAsync(new DragEventArgs());
        await table.Instance.LayOutDroppedCard((int)Suit.Diamonds, 8, 162, 103);

        var boardCard = table.Find(".board > .playing-card[data-board-x='162'][data-board-y='103']");
        await table.Instance.MoveBoardEntry(int.Parse(boardCard.GetAttribute("data-board-entry")!), 217, 115);

        const string position = "[data-board-x='217'][data-board-y='115']";
        Assert.That(table.Find(".board > .playing-card" + position).GetAttribute("aria-label"), Is.EqualTo("Ruter 8"));
        Assert.That(table.FindAll(".card-slot"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du lade ut"));

        var moveSound = context.JSInterop.SetupVoid("byggkasino.play", _ => true);
        table.Find(".hand-zone [aria-label='Klöver 4']").Click();
        table.Find(".board > .playing-card" + position).Click();
        var build = table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 12").ClickAsync(new MouseEventArgs());
        table.WaitForElement(".board > .build-card" + position);

        table.Find(".undo-move").Click();
        moveSound.SetVoidResult();
        await build;
        Assert.That(table.Find(".board > .playing-card" + position).GetAttribute("aria-label"), Is.EqualTo("Ruter 8"));
    }

    [Test]
    public async Task DoubleClickingAHandCardPlaysItInAnAutomaticPosition()
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        var card = table.Find(".hand-zone .playing-card");
        var label = card.QuerySelector(".card-corner")!.TextContent + card.QuerySelector("strong")!.TextContent;

        card.Click();
        card.Click();
        await card.DoubleClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain($"Du lade ut {label}"));
        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(3));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task UndoRestoresTheTableBeforeTheHumanMove(bool computerHasFinished)
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);
        var hand = table.FindAll(".hand-zone .playing-card").Select(card => card.GetAttribute("aria-label")).ToArray();
        var board = table.FindAll(".board .playing-card").Select(card => card.GetAttribute("aria-label")).ToArray();
        var history = table.Find(".history-list").TextContent;
        var play = table.Find(".hand-zone .playing-card").DoubleClickAsync(new MouseEventArgs());

        if (computerHasFinished)
        {
            await play;
            Assert.That(table.FindAll(".computer-move"), Has.Count.EqualTo(1));
        }
        else
        {
            table.WaitForElement(".board .computer-played-card");
            Assert.That(table.Find(".score-row.active").TextContent, Does.Not.Contain("Först i given"));
            Assert.That(table.FindAll(".score-row").Single(row => row.TextContent.Contains("Först i given")).QuerySelector("strong")!.TextContent, Is.EqualTo("Du"));
        }

        table.Find(".undo-move").Click();
        await play;

        Assert.That(table.FindAll(".hand-zone .playing-card").Select(card => card.GetAttribute("aria-label")), Is.EqualTo(hand));
        Assert.That(table.FindAll(".board .playing-card").Select(card => card.GetAttribute("aria-label")), Is.EqualTo(board));
        Assert.That(table.Find(".history-list").TextContent, Is.EqualTo(history));
        Assert.That(table.FindAll(".computer-move, .computer-played-card, .undo-move"), Is.Empty);
    }

    [Test]
    public async Task CapturingTheFirstTableCardMovesTheOtherCardsLeft()
    {
        var opening = Enumerable.Range(0, 1000)
            .Select(seed => (Seed: seed, Match: new InteractiveGame(2, false, new Random(seed))))
            .First(opening => opening.Match.CurrentSeat == 0 && opening.Match.Deal.MoveCandidates.Any(move => move is { Kind: MoveKind.Capture, Selection: 1 }));
        var capturedWith = opening.Match.Deal.MoveCandidates.First(move => move is { Kind: MoveKind.Capture, Selection: 1 }).Card;
        using var context = CreateContext(new Random(opening.Seed));
        var moveSound = context.JSInterop.SetupVoid("byggkasino.play", _ => true);
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);
        var boardBefore = table.FindAll(".board > .playing-card").Select(card => card.TextContent).ToArray();

        table.FindAll(".hand-zone button").Single(card => card.QuerySelector(".card-corner")!.TextContent + card.QuerySelector("strong")!.TextContent == capturedWith.ToString()).Click();
        table.Find(".board > .playing-card").Click();
        var capture = table.Find(".action-panel .primary").ClickAsync(new MouseEventArgs());
        table.WaitForAssertion(() =>
        {
            var slots = table.Find(".board").Children;
            Assert.That(slots.Take(boardBefore.Length - 1).Select(card => card.TextContent), Is.EqualTo(boardBefore.Skip(1)));
        });

        table.Find(".undo-move").Click();
        moveSound.SetVoidResult();
        await capture;
        Assert.That(table.Find(".board").Children.Take(boardBefore.Length).Select(card => card.TextContent), Is.EqualTo(boardBefore));
    }

    [Test]
    public async Task LooseCardsCompactAndFillTheFirstGapBeforeAFixedBuild()
    {
        using var context = CreateContext(new Random(19));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Ruter 8']").Click();
        table.Find(".board [aria-label='Spader E']").Click();
        var build = table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 9");
        await build.ClickAsync(new MouseEventArgs());
        var slotsBefore = table.Find(".board").Children.ToArray();
        var buildSlot = Array.FindIndex(slotsBefore, slot => slot.ClassList.Contains("build-card"));
        Assert.That(slotsBefore[buildSlot].GetAttribute("draggable"), Is.EqualTo("true"));
        var lastCard = slotsBefore.Last(slot => slot.ClassList.Contains("playing-card"));
        Assert.That(Array.IndexOf(slotsBefore, lastCard), Is.GreaterThan(buildSlot));
        var buildText = slotsBefore[buildSlot].TextContent;
        var lastCardText = lastCard.TextContent;

        var moveSound = context.JSInterop.SetupVoid("byggkasino.play", _ => true);
        table.Find(".hand-zone [aria-label='Spader D']").Click();
        table.Find(".board [aria-label='Klöver D']").Click();
        table.Find(".board [aria-label='Ruter D']").Click();
        var capture = table.Find(".action-panel .primary").ClickAsync(new MouseEventArgs());
        table.WaitForAssertion(() =>
        {
            var slots = table.Find(".board").Children;
            Assert.That(slots[buildSlot].ClassList, Does.Contain("build-card"));
            Assert.That(slots[buildSlot].HasAttribute("draggable"), Is.False);
            Assert.That(slots[buildSlot].TextContent, Is.EqualTo(buildText));
            Assert.That(slots[buildSlot - 2].TextContent, Is.EqualTo(lastCardText));
            Assert.That(slots[buildSlot - 1].ClassList, Does.Contain("board-placeholder"));
        });

        moveSound.SetVoidResult();
        await capture;

        var slotsAfter = table.Find(".board").Children;
        Assert.That(slotsAfter[buildSlot - 1].GetAttribute("aria-label"), Is.EqualTo("Hjärter 7"));
        Assert.That(slotsAfter[buildSlot].TextContent, Is.EqualTo(buildText));
    }

    [Test]
    public async Task ContinuingABuildKeepsItsBoardSlot()
    {
        using var context = CreateContext(new Random(251));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        var originalSlot = Array.FindIndex(table.Find(".board").Children.ToArray(), slot => slot.GetAttribute("aria-label") == "Spader 9");
        table.Find(".hand-zone [aria-label='Klöver 3']").Click();
        table.Find(".board [aria-label='Spader 9']").Click();
        var build = table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 12");
        await build.ClickAsync(new MouseEventArgs());
        var slots = table.Find(".board").Children.ToArray();
        var buildSlot = Array.FindIndex(slots, slot => slot.ClassList.Contains("build-card"));
        Assert.That(buildSlot, Is.EqualTo(originalSlot));
        Assert.That(slots.Skip(buildSlot + 1).Any(slot => slot.ClassList.Contains("playing-card")), Is.True);

        var moveSound = context.JSInterop.SetupVoid("byggkasino.play", _ => true);
        table.Find(".hand-zone [aria-label='Ruter D']").Click();
        table.Find(".board .build-card").Click();
        var continuation = table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 2 × 12").ClickAsync(new MouseEventArgs());
        table.WaitForAssertion(() =>
        {
            var continuedBuild = table.Find(".board").Children[buildSlot];
            Assert.That(continuedBuild.ClassList, Does.Contain("build-card"));
            Assert.That(continuedBuild.QuerySelector(".build-value")!.TextContent, Is.EqualTo("2 × 12"));
            Assert.That(continuedBuild.QuerySelectorAll(".build-cards .playing-card:not(.mini-card)"), Has.Length.EqualTo(3));
        });

        table.Find(".undo-move").Click();
        moveSound.SetVoidResult();
        await continuation;
    }

    [Test]
    public async Task DroppingAnAceOnAKingBuildsFourteenDespiteUnselectedTableCombinations()
    {
        using var context = CreateContext(new Random(701));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label^='Hjärter E,']"), table.Find(".board [aria-label='Spader K']"));

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 14 med K♠ E♥"));
    }

    [Test]
    public async Task BuildingAgainWithOneJackUsesTheExistingPileAndItsPosition()
    {
        using var context = CreateContext(new Random(170));
        var table = context.Render<GameTable>();
        table.Find("#strategy-1").Change("Taktisk");
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Hjärter 6']").Click();
        table.Find(".board [aria-label='Ruter 5']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 11").ClickAsync(new MouseEventArgs());

        var pile = table.Find(".board .build-card[draggable='true']");
        await table.Instance.MoveBoardEntry(int.Parse(pile.GetAttribute("data-board-entry")!), 160, 95);
        table.Find(".hand-zone [aria-label^='Spader E,']").Click();
        table.Find(".board [aria-label='Klöver 10']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 2 × 11").ClickAsync(new MouseEventArgs());

        var combined = table.FindAll(".board .build-card[draggable='true']").Single();
        Assert.That(combined.QuerySelector(".build-value")!.TextContent, Is.EqualTo("2 × 11"));
        Assert.That(combined.QuerySelectorAll(".playing-card"), Has.Length.EqualTo(4));
        Assert.That(combined.GetAttribute("data-board-x"), Is.EqualTo("160"));
        Assert.That(combined.GetAttribute("data-board-y"), Is.EqualTo("95"));
    }

    [Test]
    public async Task StartingWithASevenCanBuildTwoSixteensWhenBothGroupsAreSelected()
    {
        using var context = CreateContext(new Random(23060));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Ruter 7']").Click();
        table.Find(".board [aria-label='Hjärter 9']").Click();
        table.Find(".board [aria-label='Klöver 10']").Click();
        table.Find(".board [aria-label='Klöver 6']").Click();

        var build = table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 2 × 16");
        await build.ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 2 × 16"));
        Assert.That(table.FindAll(".hand-zone [aria-label^='Ruter 10,']"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task DroppingASevenOnOnlyANineBuildsASingleSixteenImmediately()
    {
        using var context = CreateContext(new Random(23060));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label='Ruter 7']"), table.Find(".board [aria-label='Hjärter 9']"));

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 16 med 9♥ 7♦"));
    }

    [Test]
    public async Task DroppingFourOnSixBuildsTenImmediately()
    {
        var (seed, boardIndex) = FindOpeningDrop(4, 6, [10]);
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label$=' 4']"), table.FindAll(".board .playing-card")[boardIndex]);

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 10"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task DraggingLittleTwoOntoSevenBuildsNine(bool hasPreviousSelection)
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);

        if (hasPreviousSelection)
        {
            table.Find(".hand-zone [aria-label='Ruter Kn']").Click();
            table.Find(".board [aria-label='Spader 10']").Click();
        }

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label^='Spader 2,']"), table.Find(".board [aria-label='Ruter 7']"));

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 9 med 7♦ 2♠"));
    }

    [TestCase("2 × 7")]
    [TestCase("14")]
    public async Task DroppingSevenOnSevenWaitsForTheChosenBuild(string chosenBuild)
    {
        var (seed, boardIndex) = FindOpeningDrop(7, 7, [7, 14]);
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label$=' 7']"), table.FindAll(".board .playing-card")[boardIndex]);

        Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du byggde"));
        var choices = table.FindAll(".action-panel .game-actions .button");
        Assert.That(choices.Select(button => button.TextContent), Is.SupersetOf(new[] { "Ta in", "Bygg till 2 × 7", "Bygg till 14" }));

        await choices.Single(button => button.TextContent == $"Bygg till {chosenBuild}").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain($"Du byggde till {chosenBuild}"));
    }

    [TestCase("2 × 7")]
    [TestCase("14")]
    public async Task DroppingAnAceOnSixOffersBuildsThatAlsoUseTheTableSeven(string chosenBuild)
    {
        var (seed, boardIndex) = FindOpeningDrop(1, 6, [7], 7);
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label*=' E,']"), table.FindAll(".board .playing-card")[boardIndex]);

        Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du byggde"));
        var options = table.FindAll(".action-panel .game-actions .button");
        Assert.That(options.Select(button => button.TextContent), Does.Contain("Bygg till 7"));
        await options.First(button => button.TextContent.StartsWith($"Bygg till {chosenBuild} inklusive 7", StringComparison.Ordinal)).ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain($"Du byggde till {chosenBuild}"));
    }

    [Test]
    public async Task DroppingASevenOnASevenBuildCanCaptureTheLooseSevenToo()
    {
        var (seed, boardIndex) = FindOpeningDrop(1, 6, [7], 7, keepBothSevens: true);
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);
        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label*=' E,']"), table.FindAll(".board .playing-card")[boardIndex]);
        await table.FindAll(".action-panel .game-actions .button").Single(button => button.TextContent == "Bygg till 7").ClickAsync(new MouseEventArgs());

        var build = table.FindAll(".board .build-card[draggable='true']").Single();
        Assert.That(build.QuerySelector(".build-value")!.TextContent, Is.EqualTo("Bygge 7"));
        Assert.That(build.QuerySelector("small"), Is.Null);
        Assert.That(build.QuerySelectorAll(".build-cards .playing-card .card-corner").Select(corner => corner.TextContent), Is.EqualTo(new[] { "6", "E" }));
        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label$=' 7']"), build);

        Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du tog in"));
        await table.FindAll(".action-panel .game-actions .button").First(button => button.TextContent.StartsWith("Ta in inklusive 7", StringComparison.Ordinal)).ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Match("Du tog in [^.]*7[♣♦♥♠][^.]* med 7"));
        var valueCards = table.FindAll(".score-row").First().QuerySelectorAll("[aria-label='Tagna värdekort'] .mini-card");
        Assert.That(valueCards.Select(card => card.QuerySelector(".card-corner")!.TextContent), Does.Contain("E"));
        Assert.That(valueCards.Select(card => card.QuerySelector(".card-corner")!.TextContent), Does.Not.Contain("7"));
    }

    [Test]
    public async Task DroppingOnOpenBoardSpaceTrailsAThreeEvenWhenAThreeCanBeCaptured()
    {
        var (seed, boardIndex) = FindOpeningDrop(3, 3, []);
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);

        table.Find(".hand-zone [aria-label$=' 3']").Click();
        table.FindAll(".board .playing-card")[boardIndex].Click();
        Assert.That(table.Find(".action-panel .game-actions .button").TextContent, Is.EqualTo("Ta in"));

        var three = table.Find(".hand-zone [aria-label$=' 3']");
        await table.Instance.LayOutDroppedCard(int.Parse(three.GetAttribute("data-card-suit")!), 3, 162, 103);

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du lade ut 3"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DroppingTheLastAceCapturesItsBuildAndALooseGroupOfFourteen(bool dropOnBuild)
    {
        using var context = CreateContext(new Random(82682));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label^='Ruter E,']").Click();
        table.Find(".board [aria-label='Klöver K']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 14").ClickAsync(new MouseEventArgs());
        await table.Find(".hand-zone [aria-label='Hjärter K']").DoubleClickAsync(new MouseEventArgs());
        await table.Find(".hand-zone [aria-label='Klöver 5']").DoubleClickAsync(new MouseEventArgs());

        var ace = table.Find(".hand-zone [aria-label^='Hjärter E,']");
        Assert.That(ace.HasAttribute("data-can-lay-out"), Is.False);
        var target = table.Find(dropOnBuild ? ".board .build-card" : ".board [aria-label='Hjärter 4']");
        await DropOnEntryAsync(table, ace, target);

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du tog in 5♥ 4♥ K♣ E♦ 5♣ med E♥"));
    }

    [Test]
    public async Task DroppingTheLastNineCapturesBothTableNinesImmediately()
    {
        const string opponent = "Taktisk";
        var (seed, tableNines) = FindLastNineDrop(PlayerStrategies.Create(opponent, 2, null));
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        table.Find("#strategy-1").Change(opponent);
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await StartPlayingAsync(table);

        for (var index = 0; index < 3; index++)
        {
            var otherCard = table.Find(".hand-zone .playing-card:not([aria-label$=' 9'])");
            await table.Instance.LayOutDroppedCard(int.Parse(otherCard.GetAttribute("data-card-suit")!), int.Parse(otherCard.GetAttribute("data-card-rank")!), 162, 103 + index * 90);
        }

        var lastCard = table.FindAll(".hand-zone .playing-card").Single();
        await DropOnEntryAsync(table, lastCard, table.Find(".board button[aria-label$=' 9']"));

        Assert.That(table.Find(".history-list").TextContent, Does.Contain($"Du tog in {string.Join(" ", tableNines)} med 9"));
    }

    [Test]
    public async Task EachComputersLatestMoveShowsItsPlayedAndSelectedCardsAfterTheTurn()
    {
        var seed = Enumerable.Range(0, 100).First(candidate => new Random(candidate).Next(3) == 0);
        var random = new Random(seed);
        var game = new InteractiveGame(3, false, random);
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(3));
        var computerMoves = Enumerable.Range(0, 2).Select(_ => game.Play(game.Deal.ChooseMove(strategy, random))).ToArray();
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        table.Find("#player-count").Change("3");
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        var openingTurns = StartPlayingAsync(table);
        table.WaitForAssertion(() =>
        {
            var playedCard = table.Find(".board .computer-played-card .card-corner");
            Assert.That(playedCard.TextContent, Is.EqualTo(computerMoves[0].Move.Card.Label));
            Assert.That(table.Find(".hand-zone h3").TextContent, Is.EqualTo("Handen"));
            Assert.That(table.FindAll(".hand-zone button"), Is.Empty);
            var hand = table.FindAll(".hand-zone .playing-card").Select(card => card.QuerySelector(".card-corner")!.TextContent + card.QuerySelector("strong")!.TextContent);
            Assert.That(hand, Is.EquivalentTo(game.Deal.Hand(0).Select(card => card.ToString())));
        });
        await openingTurns;
        table.Find(".hand-zone .playing-card").Click();

        var displayedMoves = table.FindAll(".computer-move");
        Assert.That(displayedMoves, Has.Count.EqualTo(2));

        for (var index = 0; index < displayedMoves.Count; index++)
        {
            var result = computerMoves[index];
            var displayedMove = displayedMoves[index];
            Assert.That(displayedMove.QuerySelector(".computer-move-heading strong")!.TextContent, Is.EqualTo($"Dator {result.Player}"));
            var cards = displayedMove.QuerySelectorAll(".playing-card").Select(card => card.TextContent.Trim()).ToArray();
            var expectedCards = result.Cards.Where(card => card != result.Move.Card).Prepend(result.Move.Card).Select(card => card.ToString());
            Assert.That(cards, Is.EqualTo(expectedCards));
        }

        var playedSounds = context.JSInterop.Invocations.Where(invocation => invocation.Identifier == "byggkasino.play").Select(invocation => invocation.Arguments.Single());
        Assert.That(playedSounds, Is.EqualTo(computerMoves.Where(result => result.Sweep is false).Select(result => result.Move.Kind == MoveKind.Capture)));
        Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == "byggkasino.sweep"), Is.EqualTo(computerMoves.Count(result => result.Sweep)));
    }

    private static Task DropOnEntryAsync(IRenderedComponent<GameTable> table, IElement card, IElement target) =>
        table.Instance.PlayDroppedCardOnEntry(int.Parse(card.GetAttribute("data-card-suit")!), int.Parse(card.GetAttribute("data-card-rank")!), int.Parse(target.GetAttribute("data-board-entry")!));

    private static Task StartPlayingAsync(IRenderedComponent<GameTable> table)
    {
        table.Find("button.start-button").Click();

        return table.Find("button.deal-button").ClickAsync(new MouseEventArgs());
    }

    private static BunitContext CreateContext(Random? random = null, Func<int, OpeningDraw>? drawOpeningCards = null)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var matchRandom = random ?? new Random();
        context.Services.AddSingleton(matchRandom);
        context.Services.AddSingleton<Func<int, OpeningDraw>>(drawOpeningCards ?? (playerCount =>
        {
            var dealer = matchRandom.Next(playerCount);
            var round = Enumerable.Range(0, playerCount).Select(seat => new OpeningDraw.DrawnCard(seat, new Card(Suit.Clubs, seat == dealer ? 1 : seat + 2))).ToArray();

            return new OpeningDraw(dealer, [round]);
        }));

        return context;
    }

    private static (int Seed, Card[] TableNines) FindLastNineDrop(IPlayerStrategy strategy)
    {
        for (var seed = 0; seed < 1000; seed++)
        {
            var random = new Random(seed);
            var match = new InteractiveGame(2, false, random);
            var hand = match.Deal.Hand(0);

            if (match.CurrentSeat != 0 || hand.Count(card => card.Rank == 9) != 1)
            {
                continue;
            }

            foreach (var card in hand.Where(card => card.Rank != 9).OrderBy(card => card.HandValue).ThenBy(card => card.Suit).ToArray())
            {
                match.Play(new Move(card, MoveKind.Trail));
                match.Play(match.Deal.ChooseMove(strategy, random));
            }

            var nines = match.Deal.Table.Where(entry => entry.IsBuild is false && entry.Value == 9).Select(entry => entry.Cards[0]).ToArray();
            var captures = match.Deal.MoveCandidates.Where(move => move.Kind == MoveKind.Capture).ToArray();

            if (nines.Length == 2 && captures.All(move => MoveRules.SelectedIndices(move.Selection).All(index => nines.Contains(match.Deal.Table[index].Cards[0]))))
            {
                return (seed, nines);
            }
        }

        throw new InvalidOperationException("No deal leaves the final nine with two table nines to capture.");
    }

    private static (int Seed, int BoardIndex) FindOpeningDrop(int playedRank, int boardRank, int[] buildValues, int? extraRank = null, bool keepBothSevens = false)
    {
        for (var seed = 0; seed < 100_000; seed++)
        {
            var random = new Random(seed);
            var match = new InteractiveGame(2, false, random);

            if (match.CurrentSeat is not 0)
            {
                continue;
            }

            var hand = match.Deal.Hand(0).Where(card => card.Rank == playedRank).OrderBy(card => card.Suit).ToArray();

            if (hand.Length == 0)
            {
                continue;
            }

            for (var boardIndex = 0; boardIndex < match.Deal.Table.Count; boardIndex++)
            {
                var entry = match.Deal.Table[boardIndex];

                var selection = 1UL << boardIndex;

                if (entry.Value != boardRank || match.Deal.MatchingMoves(hand[0], selection).Where(move => move.Kind == MoveKind.Build).Select(move => move.BuildValue).Order().SequenceEqual(buildValues) is false)
                {
                    continue;
                }

                var largerBuilds = match.Deal.MoveCandidates.Where(move => move.Card == hand[0] && move.Kind == MoveKind.Build && move.Selection != selection && (move.Selection & selection) == selection);

                if (extraRank is null && (playedRank == boardRank || largerBuilds.Any() is false))
                {
                    return (seed, boardIndex);
                }

                if (extraRank is not null && largerBuilds.Any(move => move.BuildValue == 14 && MoveRules.SelectedIndices(move.Selection & ~selection).Select(index => match.Deal.Table[index].Value).SequenceEqual([extraRank.Value])))
                {
                    if (keepBothSevens is false)
                    {
                        return (seed, boardIndex);
                    }

                    match.Play(new Move(hand[0], MoveKind.Build, selection, 7));
                    var opponent = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));
                    match.Play(match.Deal.ChooseMove(opponent, random));

                    if (match.Deal.Table.Any(card => card is { Value: 7, Owner: 0 }) && match.Deal.Table.Any(card => card is { Value: 7, IsBuild: false }))
                    {
                        return (seed, boardIndex);
                    }

                    break;
                }
            }
        }

        throw new InvalidOperationException("No opening deal matches the requested drop.");
    }
}
