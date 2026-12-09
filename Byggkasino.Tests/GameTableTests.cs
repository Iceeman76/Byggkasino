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

        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());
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

    [Test]
    public async Task ComputerSweepAlsoPlaysTheFanfare()
    {
        using var context = CreateContext(new Random(70));
        var table = context.Render<GameTable>();
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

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

        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

        Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == "byggkasino.shuffle"), Is.EqualTo(sound ? 1 : 0));
    }

    [Test]
    public async Task SweepAvoidanceCanBeEditedAndSavedForTheTable()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#opponent-sweep").Change("11");
        var save = lab.FindAll(".parameter-actions button").Single(button => button.TextContent == "Använd vid spelbordet");
        await save.ClickAsync(new MouseEventArgs());

        var invocation = context.JSInterop.Invocations.Single(call => call.Identifier == "byggkasino.save");
        Assert.That(invocation.Arguments[0], Is.EqualTo("trained"));
        Assert.That(StrategyFile.Read((string)invocation.Arguments[1]!).OpponentSweep, Is.EqualTo(11));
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
    public async Task OnlyOneHumanCanPlayAndTheEmptySlotTrailsTheSelectedCard()
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        Assert.That(table.FindAll("#human-count option").Select(option => option.GetAttribute("value")), Is.EqualTo(new[] { "0", "1" }));
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());
        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(4));
        table.Find(".hand-zone button").Click();
        await table.Find(".card-slot").ClickAsync(new MouseEventArgs());

        Assert.That(table.FindAll(".hand-zone button"), Has.Count.EqualTo(3));
        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du lade ut"));
        Assert.That(context.JSInterop.Invocations.Count(invocation => invocation.Identifier == "byggkasino.play"), Is.GreaterThanOrEqualTo(1));
    }

    [Test]
    public async Task DraggingFromTheHandOntoTheEmptySlotPlaysTheCard()
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

        await table.Find(".hand-zone [draggable=true]").DragStartAsync(new DragEventArgs());
        await table.Find(".card-slot").DropAsync(new DragEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du lade ut"));
    }

    [Test]
    public async Task DoubleClickingAHandCardPlaysItOnTheEmptySlot()
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());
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
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());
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
        }

        table.Find(".undo-move").Click();
        await play;

        Assert.That(table.FindAll(".hand-zone .playing-card").Select(card => card.GetAttribute("aria-label")), Is.EqualTo(hand));
        Assert.That(table.FindAll(".board .playing-card").Select(card => card.GetAttribute("aria-label")), Is.EqualTo(board));
        Assert.That(table.Find(".history-list").TextContent, Is.EqualTo(history));
        Assert.That(table.FindAll(".computer-move, .computer-played-card, .undo-move"), Is.Empty);
    }

    [Test]
    public async Task DroppingFourOnSixBuildsTenImmediately()
    {
        var (seed, boardIndex) = FindOpeningDrop(4, 6, [10]);
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

        await table.Find(".hand-zone [aria-label$=' 4']").DragStartAsync(new DragEventArgs());
        await table.FindAll(".board .playing-card")[boardIndex].DropAsync(new DragEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 10"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task DraggingLittleTwoOntoSevenBuildsNine(bool hasPreviousSelection)
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

        if (hasPreviousSelection)
        {
            table.Find(".hand-zone [aria-label='Ruter Kn']").Click();
            table.Find(".board [aria-label='Spader 10']").Click();
        }

        await table.Find(".hand-zone [aria-label^='Spader 2,']").DragStartAsync(new DragEventArgs());
        await table.Find(".board [aria-label='Ruter 7']").DropAsync(new DragEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 9 med 7♦ 2♠"));
    }

    [TestCase("2 × 7")]
    [TestCase("14")]
    public async Task DroppingSevenOnSevenWaitsForTheChosenBuild(string chosenBuild)
    {
        var (seed, boardIndex) = FindOpeningDrop(7, 7, [7, 14]);
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

        await table.Find(".hand-zone [aria-label$=' 7']").DragStartAsync(new DragEventArgs());
        await table.FindAll(".board .playing-card")[boardIndex].DropAsync(new DragEventArgs());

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
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

        await table.Find(".hand-zone [aria-label*=' E,']").DragStartAsync(new DragEventArgs());
        await table.FindAll(".board .playing-card")[boardIndex].DropAsync(new DragEventArgs());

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
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());
        await table.Find(".hand-zone [aria-label*=' E,']").DragStartAsync(new DragEventArgs());
        await table.FindAll(".board .playing-card")[boardIndex].DropAsync(new DragEventArgs());
        await table.FindAll(".action-panel .game-actions .button").Single(button => button.TextContent == "Bygg till 7").ClickAsync(new MouseEventArgs());

        await table.Find(".hand-zone [aria-label$=' 7']").DragStartAsync(new DragEventArgs());
        var build = table.FindAll(".board .build-card").Single(button => button.QuerySelector("small")?.TextContent == "Du");
        Assert.That(build.QuerySelector(".build-value")!.TextContent, Is.EqualTo("Bygge 7"));
        Assert.That(build.QuerySelectorAll(".build-cards .mini-card .card-corner").Select(corner => corner.TextContent), Is.EqualTo(new[] { "6", "E" }));
        await build.DropAsync(new DragEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du tog in"));
        await table.FindAll(".action-panel .game-actions .button").First(button => button.TextContent.StartsWith("Ta in inklusive 7", StringComparison.Ordinal)).ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Match("Du tog in [^.]*7[♣♦♥♠][^.]* med 7"));
        var valueCards = table.FindAll(".score-row").First().QuerySelectorAll("[aria-label='Tagna värdekort'] .mini-card");
        Assert.That(valueCards.Select(card => card.QuerySelector(".card-corner")!.TextContent), Does.Contain("E"));
        Assert.That(valueCards.Select(card => card.QuerySelector(".card-corner")!.TextContent), Does.Not.Contain("7"));
    }

    [Test]
    public async Task TheEmptySlotTrailsAThreeEvenWhenAThreeCanBeCaptured()
    {
        var (seed, boardIndex) = FindOpeningDrop(3, 3, []);
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

        table.Find(".hand-zone [aria-label$=' 3']").Click();
        table.FindAll(".board .playing-card")[boardIndex].Click();
        Assert.That(table.Find(".action-panel .game-actions .button").TextContent, Is.EqualTo("Ta in"));

        await table.Find(".hand-zone [aria-label$=' 3']").DragStartAsync(new DragEventArgs());
        await table.Find(".card-slot").DropAsync(new DragEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du lade ut 3"));
    }

    [Test]
    public async Task DroppingTheLastNineCapturesBothTableNinesImmediately()
    {
        var (seed, tableNines) = FindLastNineDrop();
        using var context = CreateContext(new Random(seed));
        var table = context.Render<GameTable>();
        await table.Find(".turbo-switch").ClickAsync(new MouseEventArgs());
        await table.Find("button.start-button").ClickAsync(new MouseEventArgs());

        for (var index = 0; index < 3; index++)
        {
            var otherCard = table.Find(".hand-zone .playing-card:not([aria-label$=' 9'])");
            await otherCard.DragStartAsync(new DragEventArgs());
            await table.Find(".card-slot").DropAsync(new DragEventArgs());
        }

        var lastCard = table.FindAll(".hand-zone .playing-card").Single();
        await lastCard.DragStartAsync(new DragEventArgs());
        await table.Find(".board button[aria-label$=' 9']").DropAsync(new DragEventArgs());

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
        var openingTurns = table.Find("button.start-button").ClickAsync(new MouseEventArgs());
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

    private static BunitContext CreateContext(Random? random = null)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(random ?? new Random());

        return context;
    }

    private static (int Seed, Card[] TableNines) FindLastNineDrop()
    {
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));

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
