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
        table.Find(".speed-control input[value='Fast']").Change("Fast");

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
        var (seed, capture) = Enumerable.Range(0, 1000).SelectMany(seed =>
        {
            var deal = new Game(2, 1, new Random(seed));

            return deal.MoveCandidates.Any(move => move is { Kind: MoveKind.Capture, Selection: 0b1111 })
                ? deal.MoveCandidates.Where(move => move is { Kind: MoveKind.Capture, Selection: not 0b1111 }).Select(move => (seed, move))
                : [];
        }).First();
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        var checkbox = table.Find("#move-help");
        Assert.That(checkbox.HasAttribute("checked"), Is.False);

        if (enableHelp)
        {
            checkbox.Change(true);
        }

        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        table.Find($".hand-zone [data-card-suit='{(int)capture.Card.Suit}'][data-card-rank='{capture.Card.Rank}']").Click();

        foreach (var index in MoveRules.SelectedIndices(capture.Selection))
        {
            table.Find($".board [data-board-entry='{index}']").Click();
        }

        await table.FindAll(".action-panel .primary").Single(button => button.TextContent == "Ta in").ClickAsync(new MouseEventArgs());

        if (enableHelp)
        {
            Assert.That(table.Find(".has-move-warning").TextContent, Does.Contain("göra en tabbe"));
            Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(4));
            var choice = followAdvice ? ".play-advice" : ".keep-move";
            await table.Find(choice).ClickAsync(new MouseEventArgs());
        }

        var history = table.Find(".history-list").TextContent;
        Assert.That(history, Does.Contain("Du tog in"));
        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
    }

    [Test]
    public async Task MoveHelpExplainsAMissedBuildToAValueCard()
    {
        var seed = Enumerable.Range(0, 1000).First(seed =>
        {
            var game = new Game(2, 1, new Random(seed));
            return game.MoveCandidates.All(move => move.Kind is not MoveKind.Capture) &&
                   game.Table.All(entry => entry.Cards[0].Points == 0) &&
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

        Assert.That(table.Find(".has-move-warning").TextContent, Does.Contain("bygga till ett värdekort på handen"));
        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(4));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CaptureRequiresStoranWhenItMatchesTheHandCard(bool playsTen)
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

        var capture = table.Find(".action-panel .primary");
        Assert.That(capture.TextContent, Is.EqualTo(playsTen ? "Ta in inklusive 10♦" : "Ta in"));
        await capture.ClickAsync(new MouseEventArgs());

        Assert.That(table.FindAll(".has-move-warning"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Does.Contain(playsTen ? "Du tog in 10♥ 10♦ med 10♣" : "Du tog in K♣ med K♥"));
    }

    [Test]
    public async Task SelectingLillanAndItsBuildOffersTheFullCapture()
    {
        Card[] opening =
        [
            new(Suit.Spades, 4), new(Suit.Spades, 2), new(Suit.Hearts, 7), new(Suit.Spades, 7),
            new(Suit.Clubs, 11), new(Suit.Hearts, 8), new(Suit.Hearts, 5), new(Suit.Diamonds, 12),
            new(Suit.Clubs, 7), new(Suit.Diamonds, 7), new(Suit.Spades, 13), new(Suit.Diamonds, 13)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Spader 4']").Click();
        table.Find(".board [aria-label='Klöver Kn']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 15").ClickAsync(new MouseEventArgs());

        table.Find(".hand-zone [aria-label^='Spader 2,']").Click();
        table.Find(".board .build-card").Click();
        var capture = table.Find(".action-panel .primary");
        Assert.That(capture.TextContent, Does.StartWith("Ta in inklusive 8♥ 7"));
        await capture.ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Match("Du tog in [^.]*Kn♣ 4♠[^.]* med 2♠"));
        Assert.That(table.FindAll(".board .build-value").Select(build => build.TextContent), Does.Not.Contain("Bygge 15"));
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
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);

        for (var index = 0; index < 4; index++)
        {
            foreach (var card in table.FindAll(".hand-zone button"))
            {
                card.Click();
                var suggestion = table.FindAll(".action-panel .text-button").FirstOrDefault(button => button.TextContent == "Markera möjlig fångst");

                if (suggestion is not null)
                {
                    suggestion.Click();
                }

                var move = table.FindAll(".action-panel .primary, .trail-button").FirstOrDefault();

                if (move is not null)
                {
                    await move.ClickAsync(new MouseEventArgs());
                    break;
                }
            }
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

    [Test]
    public async Task StrategyLabSimulatesAllSelectedStrategiesInTheSameTournament()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find(".strategy-choices input[value='Direkt']").Change(true);
        lab.Find(".strategy-choices input[value='Slump']").Change(true);
        lab.Find("#simulation-matches").Change("1");
        lab.Find("#simulation-seed").Change("615");

        await lab.Find("#simulate").ClickAsync(new MouseEventArgs());

        Assert.That(lab.FindAll(".strategy-tournament tbody th").Select(cell => cell.TextContent), Is.EquivalentTo(new[] { "Optimerad", "Taktisk", "Direkt", "Slump" }));
        Assert.That(lab.Find(".strategy-tournament").TextContent, Does.Contain("Slumpfrö 615").And.Contain("Klart."));
    }

    [Test]
    public void TheGameSpeedDefaultsToNormal()
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        var controls = table.Find(".speed-control");

        Assert.That(controls.QuerySelectorAll("label").Select(label => label.TextContent.Trim()), Is.EqualTo(new[] { "Långsam", "Normal", "Snabb" }));
        Assert.That(controls.QuerySelector("input[checked]")?.GetAttribute("value"), Is.EqualTo("Normal"));
    }

    [TestCase("Slow")]
    [TestCase("Normal")]
    [TestCase("Fast")]
    public async Task GameSpeedIsSavedAndUsedAfterReopeningTheTable(string speed)
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        table.Find($".speed-control input[value='{speed}']").Change(speed);
        var saved = context.JSInterop.Invocations.Single(call => call.Identifier == "byggkasino.save");
        Assert.That(saved.Arguments, Is.EqualTo(new[] { "game-speed", speed }));

        using var reopened = CreateContext(new Random(1453));
        reopened.JSInterop.Setup<string?>("byggkasino.get", "game-speed").SetResult((string)saved.Arguments[1]!);
        var restoredTable = reopened.Render<GameTable>();
        Assert.That(restoredTable.Find(".speed-control input[checked]").GetAttribute("value"), Is.EqualTo(speed));
        await StartPlayingAsync(restoredTable);
        Assert.That(reopened.JSInterop.Invocations.Single(call => call.Identifier == "byggkasino.deal").Arguments[1], Is.EqualTo(speed));
    }

    [Test]
    public async Task OnlyOneHumanCanPlayAndCanLayOutTheSelectedCard()
    {
        using var context = CreateContext(new Random(FindOpeningWithoutCapture()));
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
        Card[] opening =
        [
            new(Suit.Diamonds, 8), new(Suit.Clubs, 4), new(Suit.Hearts, 5), new(Suit.Spades, 5),
            new(Suit.Clubs, 9), new(Suit.Diamonds, 11), new(Suit.Hearts, 12), new(Suit.Hearts, 2),
            new(Suit.Clubs, 5), new(Suit.Diamonds, 5), new(Suit.Spades, 13), new(Suit.Diamonds, 13)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find(".speed-control input[value='Fast']").Change("Fast");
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
        using var context = CreateContext(new Random(FindOpeningWithoutCapture()));
        var table = context.Render<GameTable>();
        table.Find(".speed-control input[value='Fast']").Change("Fast");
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
    public async Task DroppingFourOnSixBuildsTenImmediately()
    {
        Card[] opening =
        [
            new(Suit.Hearts, 4), new(Suit.Clubs, 10), new(Suit.Hearts, 5), new(Suit.Spades, 5),
            new(Suit.Diamonds, 6), new(Suit.Diamonds, 11), new(Suit.Hearts, 2), new(Suit.Hearts, 3),
            new(Suit.Clubs, 5), new(Suit.Diamonds, 5), new(Suit.Spades, 13), new(Suit.Diamonds, 13)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label='Hjärter 4']"), table.Find(".board [aria-label='Ruter 6']"));

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 10"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task DraggingLittleTwoOntoSevenBuildsNine(bool hasPreviousSelection)
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);

        if (hasPreviousSelection)
        {
            table.Find(".hand-zone [aria-label='Ruter Kn']").Click();
            table.Find(".board [aria-label='Spader 10']").Click();
        }

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label^='Spader 2,']"), table.Find(".board [aria-label='Ruter 7']"));

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 9 med 7♦ 2♠"));
    }

    [Test]
    public async Task AnAvailableKingCaptureBlocksLayingOutOnlyTheKing()
    {
        Card[] opening =
        [
            new(Suit.Spades, 13), new(Suit.Diamonds, 10), new(Suit.Hearts, 3), new(Suit.Spades, 3),
            new(Suit.Clubs, 6), new(Suit.Clubs, 9), new(Suit.Hearts, 4), new(Suit.Hearts, 2),
            new(Suit.Diamonds, 3), new(Suit.Clubs, 3), new(Suit.Hearts, 13), new(Suit.Hearts, 5)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);

        var king = table.Find(".hand-zone [aria-label='Spader K']");
        king.Click();
        Assert.That(table.FindAll(".trail-button"), Is.Empty);
        Assert.That(king.HasAttribute("data-can-lay-out"), Is.False);
        var ten = table.Find(".hand-zone [aria-label^='Ruter 10,']");
        Assert.That(ten.HasAttribute("data-can-lay-out"), Is.True);
        await table.Instance.LayOutDroppedCard((int)Suit.Spades, 13, 162, 103);
        Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du lade ut"));

        await table.Find(".hand-zone [aria-label='Spader K']").DoubleClickAsync(new MouseEventArgs());
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du tog in K♥ med K♠"));
    }

    [Test]
    public async Task FiveCanBeLaidOutWhileAceCoversAFourteenBuild()
    {
        Card[] opening =
        [
            new(Suit.Hearts, 6), new(Suit.Spades, 5), new(Suit.Hearts, 2), new(Suit.Diamonds, 2),
            new(Suit.Diamonds, 8), new(Suit.Clubs, 10), new(Suit.Spades, 1), new(Suit.Hearts, 9),
            new(Suit.Clubs, 2), new(Suit.Hearts, 3), new(Suit.Clubs, 11), new(Suit.Diamonds, 13)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Hjärter 6']").Click();
        table.Find(".board [aria-label='Ruter 8']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 14").ClickAsync(new MouseEventArgs());

        var ace = table.Find(".hand-zone [aria-label^='Spader E,']");
        Assert.That(ace.HasAttribute("data-can-lay-out"), Is.False);
        table.Find(".hand-zone [aria-label='Spader 5']").Click();
        await table.Find(".trail-button").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du lade ut 5♠"));
        Assert.That(table.Find(".board .build-value").TextContent, Is.EqualTo("Bygge 14"));
        Assert.That(table.FindAll(".hand-zone [aria-label^='Spader E,']"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task AJackCaptureDoesNotBlockBuildingTwoElevens()
    {
        Card[] opening =
        [
            new(Suit.Diamonds, 5), new(Suit.Diamonds, 9), new(Suit.Clubs, 3), new(Suit.Diamonds, 3),
            new(Suit.Clubs, 1), new(Suit.Spades, 11), new(Suit.Diamonds, 11), new(Suit.Hearts, 11),
            new(Suit.Hearts, 3), new(Suit.Spades, 3), new(Suit.Clubs, 6), new(Suit.Hearts, 1)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Ruter Kn']").Click();
        table.Find(".board [aria-label='Spader Kn']").Click();
        Assert.That(table.Find(".action-panel .primary").TextContent, Is.EqualTo("Ta in"));

        table.Find(".hand-zone [aria-label='Ruter 9']").Click();
        table.Find(".board [aria-label='Klöver E']").Click();
        table.Find(".board [aria-label='Hjärter E']").Click();
        Assert.That(table.Find(".hand-zone [aria-label='Ruter 9']").HasAttribute("data-can-lay-out"), Is.True);
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 2 × 11").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".board .build-value").TextContent, Is.EqualTo("2 × 11"));
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 2 × 11"));
        Assert.That(table.FindAll(".hand-zone [aria-label$=' Kn']"), Has.Count.EqualTo(2));
    }

    [TestCase(5)]
    [TestCase(6)]
    public async Task DoubleClickingAKingCapturesTheKingAndSevenPlusSix(int lastTableRank)
    {
        Card[] opening =
        [
            new(Suit.Spades, 13), new(Suit.Diamonds, 10), new(Suit.Hearts, 3), new(Suit.Spades, 3),
            new(Suit.Clubs, 6), new(Suit.Diamonds, 7), new(Suit.Hearts, 4), new(Suit.Hearts, 2),
            new(Suit.Diamonds, 3), new(Suit.Clubs, 3), new(Suit.Hearts, 13), new(Suit.Hearts, lastTableRank)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        await StartPlayingAsync(table);
        await table.Find(".hand-zone [aria-label='Spader K']").DoubleClickAsync(new MouseEventArgs());

        if (lastTableRank == 6)
        {
            Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du tog in"));
            var choices = table.FindAll(".action-panel .primary");
            Assert.That(choices.Select(button => button.TextContent), Is.EquivalentTo(new[] { "Ta in 6♣ 7♦ K♥", "Ta in 7♦ K♥ 6♥" }));
            await choices.Single(button => button.TextContent == "Ta in 6♣ 7♦ K♥").ClickAsync(new MouseEventArgs());
        }

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du tog in 6♣ 7♦ K♥ med K♠"));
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
        table.Find(".speed-control input[value='Fast']").Change("Fast");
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

    private static int FindOpeningWithoutCapture() => Enumerable.Range(0, 1000).First(seed =>
    {
        var match = new InteractiveGame(2, false, new Random(seed));

        return match.CurrentSeat == 0 && match.Deal.MoveCandidates.All(move => move.Kind is not MoveKind.Capture);
    });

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
}
