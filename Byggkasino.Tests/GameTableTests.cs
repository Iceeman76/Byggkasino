using AngleSharp.Dom;
using AngleSharp.Html.Dom;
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

        Assert.That(table.FindAll(".dealer-button"), Is.Empty);

        table.Find("button.start-button").Click();

        Assert.That(table.FindAll(".opening-card .playing-card").Select(card => card.GetAttribute("title")), Is.EqualTo(new[] { "Spader 2", "Ruter 9" }));
        Assert.That(table.Find(".opening-draw [role='status']").TextContent, Is.EqualTo("Ben ger första given."));
        Assert.That(table.FindAll(".active-table"), Is.Empty);
        Assert.That(table.FindAll(".score-row:has(.dealer-button) strong").Select(name => name.TextContent), Is.EqualTo(new[] { "Ben" }));

        await table.Find("button.deal-button").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Giv 1. Ben delar ut."));
        Assert.That(table.Find(".score-row.active").TextContent, Does.Contain("Du"));
        Assert.That(table.Find(".table-dealer strong").TextContent, Is.EqualTo("Ben"));
        Assert.That(table.Find(".table-dealer .dealer-button[aria-label='Dealer']").TextContent, Is.EqualTo("D"));
        Assert.That(table.FindAll(".score-row:has(.dealer-button) strong").Select(name => name.TextContent), Is.EqualTo(new[] { "Ben" }));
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

    [TestCase(MoveKind.Capture, "Du tog in")]
    [TestCase(MoveKind.Build, "Du byggde till")]
    [TestCase(MoveKind.Trail, "Du lade ut")]
    public async Task TheQuestionMarkOffersTheOptimizedMove(MoveKind kind, string playedDescription)
    {
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));
        var (seed, expectedMove) = Enumerable.Range(0, 1000)
            .Select(seed => (seed, Move: new Game(2, 1, new Random(seed)).ChooseMove(strategy, new Random(0))))
            .First(candidate => candidate.Move.Kind == kind);
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Tips");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        var history = table.Find(".history-list").TextContent;
        var hintButton = table.Find(".hand-zone .move-hint-button");

        Assert.That(hintButton.TextContent, Is.EqualTo("?"));
        Assert.That(table.FindAll(".has-move-hint"), Is.Empty);
        hintButton.Click();

        Assert.That(table.Find(".has-move-hint").TextContent, Does.Contain(expectedMove.Card.ToString()));
        Assert.That(table.FindAll(".has-move-hint p .inline-card[role='img'][aria-label]").Select(card => card.TextContent), Does.Contain(expectedMove.Card.ToString()));
        Assert.That(table.Find(".hand-zone .playing-card[aria-pressed='true']").GetAttribute("data-card-suit"), Is.EqualTo(((int)expectedMove.Card.Suit).ToString()));
        Assert.That(table.Find(".hand-zone .playing-card[aria-pressed='true']").GetAttribute("data-card-rank"), Is.EqualTo(expectedMove.Card.Rank.ToString()));
        Assert.That(table.FindAll(".board [data-board-entry][aria-pressed='true']").Select(entry => int.Parse(entry.GetAttribute("data-board-entry")!)),
            Is.EquivalentTo(MoveRules.SelectedIndices(expectedMove.Selection)));
        Assert.That(table.Find(".history-list").TextContent, Is.EqualTo(history));

        table.Find(".hide-hint").Click();
        Assert.That(table.FindAll(".has-move-hint, .hand-zone .playing-card[aria-pressed='true']"), Is.Empty);
        hintButton.Click();
        await table.Find(".play-hint").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain(playedDescription));
        var playedMove = table.FindAll(".history-list p").Single(entry => entry.TextContent.Contains(playedDescription));
        Assert.That(playedMove.QuerySelectorAll(".inline-card").Select(card => card.TextContent), Does.Contain(expectedMove.Card.ToString()));
        Assert.That(table.FindAll(".has-move-hint"), Is.Empty);
    }

    [Test]
    public async Task CoachShowsTheHintInTheSpeechBubbleAndLetsThePlayerMakeTheMove()
    {
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));
        var (seed, capture) = Enumerable.Range(0, 1000)
            .Select(seed => (seed, Move: new Game(2, 1, new Random(seed)).ChooseMove(strategy, new Random(0))))
            .First(candidate => candidate.Move.Kind is MoveKind.Capture);
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        var history = table.Find(".history-list").TextContent;
        var questionMark = table.Find(".move-hint-button");
        questionMark.Click();

        Assert.That(questionMark.GetAttribute("aria-controls"), Is.EqualTo("coach-feedback"));
        Assert.That(table.Find(".coach-bubble .coach-hint").TextContent, Does.Contain(capture.Card.ToString()));
        Assert.That(table.FindAll(".has-move-hint, .play-hint"), Is.Empty);
        Assert.That(table.FindAll(".board .hinted"), Has.Count.EqualTo(MoveRules.SelectedIndices(capture.Selection).Count()));
        Assert.That(table.FindAll(".hinted[aria-pressed='true']"), Is.Empty);
        Assert.That(table.Find(".history-list").TextContent, Is.EqualTo(history));

        table.Find(".coach-bubble .hide-hint").Click();
        Assert.That(table.FindAll(".coach-hint, .hinted"), Is.Empty);

        questionMark.Click();
        await PlayMarkedCoachMoveAsync(table);

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du tog in"));
        Assert.That(table.FindAll(".coach-hint, .hinted"), Is.Empty);
    }

    [Test]
    public async Task CompetitionIsTheDefaultPlayMode()
    {
        using var context = CreateContext(new Random(0), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();

        Assert.That(((IHtmlSelectElement)table.Find("#play-mode")).Value, Is.EqualTo("Competition"));
        await StartPlayingAsync(table);

        Assert.That(table.FindAll(".move-hint-button, .table-coach"), Is.Empty);
    }

    [TestCase("Coach", true, true)]
    [TestCase("Tips", true, false)]
    [TestCase("Competition", false, false)]
    public async Task PlayModeIsSavedAndControlsAssistance(string mode, bool hasHint, bool hasCoach)
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change(mode);

        Assert.That(context.JSInterop.Invocations.Any(call => call.Identifier == "byggkasino.save" && call.Arguments.SequenceEqual(new[] { "play-mode", mode })), Is.True);

        var (seed, capture) = Enumerable.Range(0, 100)
            .Select(seed => (seed, new Game(2, 1, new Random(seed)).MoveCandidates.FirstOrDefault(move => move.Kind is MoveKind.Capture)))
            .First(candidate => candidate.Item2.Kind is MoveKind.Capture);
        using var reopened = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        reopened.JSInterop.Setup<string?>("byggkasino.get", "play-mode").SetResult(mode);
        var restoredTable = reopened.Render<GameTable>();

        Assert.That(((IHtmlSelectElement)restoredTable.Find("#play-mode")).Value, Is.EqualTo(mode));
        await StartPlayingAsync(restoredTable);

        Assert.That(restoredTable.FindAll(".move-hint-button"), Has.Count.EqualTo(hasHint ? 1 : 0));
        Assert.That(restoredTable.FindAll(".table-coach"), Has.Count.EqualTo(hasCoach ? 1 : 0));
        var handCard = restoredTable.Find($".hand-zone [data-card-suit='{(int)capture.Card.Suit}'][data-card-rank='{capture.Card.Rank}']");
        handCard.Click();
        Assert.That(restoredTable.FindAll(".action-panel button").Any(button => button.TextContent == "Markera möjlig fångst"), Is.EqualTo(hasHint));

        if (hasHint is false)
        {
            Assert.That(restoredTable.FindAll(".action-panel .primary"), Is.Empty);

            foreach (var index in MoveRules.SelectedIndices(capture.Selection))
            {
                restoredTable.Find($".board [data-board-entry='{index}']").Click();
            }

            await restoredTable.Find(".action-panel .primary").ClickAsync(new MouseEventArgs());
            Assert.That(restoredTable.Find(".history-list").TextContent, Does.Contain("Du tog in"));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CompetitionRequiresTheCaptureButtonEvenWhenDoubleClickCouldTakeTheEight(bool multipleCaptures)
    {
        Card[] opening =
        [
            new(Suit.Clubs, 8), new(Suit.Spades, 11), new(Suit.Clubs, 3), new(Suit.Hearts, 3),
            multipleCaptures ? new(Suit.Clubs, 2) : new(Suit.Diamonds, 9), new(Suit.Hearts, 6), new(Suit.Diamonds, 4), new(Suit.Spades, 12),
            new(Suit.Spades, 3), new(Suit.Diamonds, 3), new(Suit.Hearts, 8), multipleCaptures ? new(Suit.Hearts, 2) : new(Suit.Clubs, 12)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        await table.Find(".hand-zone [aria-label='Klöver 8']").DoubleClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du tog in"));
        Assert.That(table.FindAll(".action-panel .primary"), Is.Empty);
        table.Find(".hand-zone [aria-label='Klöver 8']").Click();
        table.Find(".board [aria-label='Hjärter 8']").Click();

        if (multipleCaptures)
        {
            table.Find(".board [aria-label='Hjärter 6']").Click();
            table.Find(".board [aria-label='Hjärter 2']").Click();
        }

        await table.Find(".hand-zone [aria-label='Klöver 8']").DoubleClickAsync(new MouseEventArgs());
        Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du tog in"));
        await table.Find(".action-panel .primary").ClickAsync(new MouseEventArgs());

        var expectedCapture = multipleCaptures ? "Du tog in 6♥ 8♥ 2♥ med 8♣" : "Du tog in 8♥ med 8♣";
        Assert.That(table.Find(".history-list").TextContent, Does.Contain(expectedCapture));
    }

    [TestCase(0, "Good", "Bra drag!")]
    [TestCase(1, "Fair", "Okej drag")]
    [TestCase(2, "Poor", "dåligt drag")]
    public async Task CoachExplainsPlayedMovesAndRestoresItsMessageOnUndo(int quality, string grade, string headline)
    {
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));
        var (seed, card) = Enumerable.Range(0, 1000)
            .Select(seed =>
            {
                var game = new Game(2, 1, new Random(seed));
                var move = game.MoveCandidates.Where(move => move.Kind is MoveKind.Trail).FirstOrDefault(move =>
                {
                    var (played, best) = game.CompareMoves(strategy, move);
                    var gap = best.Score - played.Score;

                    return quality switch { 0 => gap == 0 && game.MoveCandidates.Count > 1, 1 => gap is > 0.2 and < 0.9, _ => gap > 1.2 };
                });

                return (seed, move.Card);
            })
            .First(candidate => candidate.Card.Rank > 0);
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        var openingComment = table.Find(".coach-observation").TextContent;
        table.Find($".hand-zone [data-card-suit='{(int)card.Suit}'][data-card-rank='{card.Rank}']").Click();
        await table.Find(".trail-button").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".table-coach").GetAttribute("data-grade"), Is.EqualTo(grade));
        Assert.That(table.Find(".coach-grade").TextContent, Does.Contain(headline));
        Assert.That(table.Find(".coach-feedback p").TextContent.Trim(), Is.Not.EqualTo(headline));
        Assert.That(table.FindAll(".coach-feedback p"), Has.Count.EqualTo(quality == 0 ? 1 : 2));
        Assert.That(table.FindAll(".coach-feedback p:nth-child(2) .inline-card").Count, quality == 0 ? Is.Zero : Is.Positive);
        Assert.That(table.Find(".coach-observation").TextContent, Does.Contain("Ben"));

        table.Find(".undo-move").Click();

        Assert.That(table.FindAll(".coach-grade"), Is.Empty);
        Assert.That(table.Find(".coach-observation").TextContent, Is.EqualTo(openingComment));
    }

    [Test]
    public async Task CoachRecognizesADoubleBuildWhenTheExistingBuildIsAddedAutomatically()
    {
        Card[] opening =
        [
            new(Suit.Hearts, 6), new(Suit.Hearts, 1), new(Suit.Clubs, 4), new(Suit.Hearts, 4),
            new(Suit.Spades, 8), new(Suit.Clubs, 11), new(Suit.Clubs, 3), new(Suit.Spades, 5),
            new(Suit.Spades, 4), new(Suit.Diamonds, 4), new(Suit.Diamonds, 12), new(Suit.Diamonds, 13)
        ];
        var game = new Game(2, 1, new OpeningDeckRandom(opening));
        game.Play(new Move(new Card(Suit.Hearts, 6), MoveKind.Build, 1, 14));
        game.Play(new Move(new Card(Suit.Clubs, 4), MoveKind.Trail));
        var three = new Card(Suit.Clubs, 3);
        var jackIndex = game.Table.ToList().FindIndex(entry => entry.Cards[0] == new Card(Suit.Clubs, 11));
        var buildIndex = game.Table.ToList().FindIndex(entry => entry.IsBuild);
        var automaticMove = new Move(three, MoveKind.Build, 1UL << jackIndex, 14);
        var explicitMove = automaticMove with { Selection = automaticMove.Selection | (1UL << buildIndex) };
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));
        var automatic = game.CompareMoves(strategy, automaticMove);
        var explicitBuild = game.CompareMoves(strategy, explicitMove);

        Assert.That(game.MoveCandidates, Does.Contain(automaticMove).And.Contain(explicitMove));
        Assert.That(automatic.Played with { Move = explicitMove }, Is.EqualTo(explicitBuild.Played));

        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Hjärter 6']").Click();
        table.Find(".board [aria-label='Spader 8']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 14").ClickAsync(new MouseEventArgs());

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label='Klöver 3']"), table.Find(".board [aria-label='Klöver Kn']"));

        Assert.That(table.Find(".board .build-card .build-value").TextContent, Is.EqualTo("2 × 14"));
        var feedback = table.Find(".coach-feedback").TextContent;
        Assert.That(feedback, Does.Not.Contain("Bygg till 2 × 14 med 3♣ och Kn♣ bygget på 14"));

        table.Find(".undo-move").Click();
        table.Find(".hand-zone [aria-label='Klöver 3']").Click();
        table.Find(".board [aria-label='Klöver Kn']").Click();
        table.Find(".board .build-card").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 2 × 14").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".coach-feedback").TextContent, Is.EqualTo(feedback));
    }

    [Test]
    public async Task CoachRecognizesBuildingForLillanInsteadOfAnOrdinaryCapture()
    {
        Card[] opening =
        [
            new(Suit.Clubs, 7), new(Suit.Diamonds, 9), new(Suit.Clubs, 3), new(Suit.Clubs, 4),
            new(Suit.Diamonds, 12), new(Suit.Hearts, 2), new(Suit.Spades, 11), new(Suit.Spades, 2),
            new(Suit.Diamonds, 4), new(Suit.Hearts, 4), new(Suit.Hearts, 8), new(Suit.Diamonds, 7)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        table.Find(".move-hint-button").Click();
        Assert.That(table.Find(".coach-hint").TextContent, Does.Contain("Ta in 2♥ 7♦ med 9♦"));
        table.Find(".hand-zone [aria-label='Klöver 7']").Click();
        table.Find(".board [aria-label='Hjärter 8']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 15").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".coach-grade").TextContent, Is.EqualTo("Bra bygge!"));
        Assert.That(table.Find(".coach-feedback .inline-card").GetAttribute("aria-label"), Is.EqualTo("Spader 2"));
        Assert.That(table.Find(".coach-feedback").TextContent, Does.Contain("Motståndaren behöver ett ess och Storan"));
        Assert.That(table.FindAll(".coach-feedback p"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task CoachRecognizesTakingALooseSpadeBeforeAnOwnBuildCoveredByLillan()
    {
        Card[] opening =
        [
            new(Suit.Diamonds, 11), new(Suit.Spades, 2), new(Suit.Hearts, 7), new(Suit.Clubs, 4),
            new(Suit.Diamonds, 4), new(Suit.Spades, 5), new(Suit.Hearts, 5), new(Suit.Clubs, 11),
            new(Suit.Spades, 4), new(Suit.Hearts, 4), new(Suit.Clubs, 7), new(Suit.Clubs, 12)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Ruter Kn']").Click();
        table.Find(".board [aria-label='Ruter 4']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 15").ClickAsync(new MouseEventArgs());

        table.Find(".move-hint-button").Click();
        Assert.That(table.Find(".coach-hint").TextContent, Does.Contain("bygget på 15"));
        table.Find(".hand-zone [aria-label='Hjärter 5']").Click();
        table.Find(".board [aria-label='Spader 5']").Click();
        await table.Find(".action-panel .primary").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".coach-grade").TextContent, Is.EqualTo("Rimligt att vänta."));
        Assert.That(table.Find(".coach-feedback").TextContent, Does.Contain("har kvar Lillan till ditt bygge på 15"));
        Assert.That(table.FindAll(".coach-feedback p"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task CoachRecognizesEquivalentCapturesWhenTheSpadeComesFromTheHandOrTheTable()
    {
        Card[] opening =
        [
            new(Suit.Hearts, 4), new(Suit.Clubs, 2), new(Suit.Hearts, 6), new(Suit.Hearts, 7),
            new(Suit.Spades, 10), new(Suit.Diamonds, 13), new(Suit.Diamonds, 2), new(Suit.Hearts, 3),
            new(Suit.Hearts, 10), new(Suit.Spades, 13), new(Suit.Spades, 12), new(Suit.Clubs, 4)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(0, [[new(0, new Card(Suit.Clubs, 1)), new(1, new Card(Suit.Clubs, 2))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);

        Assert.That(table.FindAll(".board [data-board-entry]").Select(card => card.GetAttribute("aria-label")), Is.EquivalentTo(new[] { "Spader 10", "Ruter K", "Spader D" }));
        table.Find(".move-hint-button").Click();
        Assert.That(table.FindAll(".coach-hint .inline-card").Select(card => card.TextContent), Is.EqualTo(new[] { "10♠", "10♥" }));
        table.Find(".hand-zone [aria-label='Spader K']").Click();
        table.Find(".board [aria-label='Ruter K']").Click();
        await table.Find(".action-panel .primary").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".coach-grade").TextContent, Is.EqualTo("Likvärdigt drag."));
        Assert.That(table.Find(".coach-feedback").TextContent, Does.Contain("lika många kort, spader och värdekortspoäng"));
        Assert.That(table.FindAll(".coach-feedback p"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task CoachRecognizesKeepingTheCoverForABuildTheOpponentLeftAlone()
    {
        Card[] opening =
        [
            new(Suit.Diamonds, 6), new(Suit.Spades, 11), new(Suit.Clubs, 10), new(Suit.Clubs, 2),
            new(Suit.Clubs, 5), new(Suit.Hearts, 6), new(Suit.Hearts, 13), new(Suit.Hearts, 1),
            new(Suit.Diamonds, 2), new(Suit.Hearts, 2), new(Suit.Clubs, 7), new(Suit.Diamonds, 3)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Ruter 6']").Click();
        table.Find(".board [aria-label='Klöver 5']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 11").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".board .build-card").TextContent, Does.Contain("Bygge 11"));
        Assert.That(table.Find(".board [aria-label='Hjärter 6']"), Is.Not.Null);
        table.Find(".hand-zone [aria-label='Hjärter K']").Click();
        await table.Find(".trail-button").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".coach-grade").TextContent, Is.EqualTo("Rimligt att vänta."));
        Assert.That(table.Find(".coach-feedback").TextContent, Does.Contain("Bygget fick ligga kvar förra varvet."));
        Assert.That(table.Find(".coach-feedback .inline-card").GetAttribute("aria-label"), Is.EqualTo("Spader Kn"));
        Assert.That(table.FindAll(".coach-feedback p"), Has.Count.EqualTo(1));
    }

    [TestCase(true, "Det blev tabbe. Det fanns ett säkrare drag.")]
    [TestCase(false, "Det där kunde ha blivit en tabbe. Det fanns ett säkrare drag.")]
    public async Task CoachUsesTheActualReplyWhenExplainingAnAvoidableSweep(bool sweep, string explanation)
    {
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));
        var (seed, card) = Enumerable.Range(0, 1000).SelectMany(seed =>
        {
            var game = new Game(2, 1, new Random(seed));

            return game.MoveCandidates.Where(move => move.Kind is MoveKind.Trail).Select(move => (seed, move));
        }).Where(candidate =>
        {
            var random = new Random(candidate.seed);
            var game = new Game(2, 1, random);
            var (played, best) = game.CompareMoves(strategy, candidate.move);

            if (best.Score - played.Score < 1 || played.SweepRisk - best.SweepRisk < 0.15)
            {
                return false;
            }

            game.Play(candidate.move);

            return game.Play(game.ChooseMove(strategy, random)).Sweep == sweep;
        }).Select(candidate => (candidate.seed, candidate.move.Card)).First();
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        table.Find($".hand-zone [data-card-suit='{(int)card.Suit}'][data-card-rank='{card.Rank}']").Click();
        await table.Find(".trail-button").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".coach-feedback p").TextContent, Is.EqualTo($"Aj, det var ett dåligt drag! {explanation}"));
        Assert.That(table.FindAll(".coach-feedback p:nth-child(2) .inline-card"), Is.Not.Empty);
    }

    [TestCase(false, "Snygg tabbe!", "Ditt enda möjliga drag tömde bordet och gav dig en tabbe.")]
    [TestCase(true, "Tabbarna kvittades!", "Ditt enda möjliga drag tömde bordet. En tabbe per spelare kvittades.")]
    public async Task CoachRecognizesASweepFromAForcedCapture(bool cancelled, string heading, string explanation)
    {
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));
        var (seed, sweepTurn) = Enumerable.Range(0, 1000).Select(seed =>
        {
            var random = new Random(seed);
            var game = new Game(2, 1, random);

            for (var turn = 0; turn < 8; turn++)
            {
                var move = game.ChooseMove(strategy, new Random(0));
                var forced = game.IsOnlyLegalMove(move);
                var result = game.Play(move);

                if (forced && result.Sweep && result.SweepCancelled == cancelled)
                {
                    return (seed, SweepTurn: turn);
                }

                game.Play(game.ChooseMove(strategy, random));
            }

            return (seed, SweepTurn: -1);
        }).First(candidate => candidate.SweepTurn >= 0);
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);

        for (var turn = 0; turn <= sweepTurn; turn++)
        {
            table.Find(".move-hint-button").Click();
            await PlayMarkedCoachMoveAsync(table);
        }

        Assert.That(table.Find(".coach-grade").TextContent, Is.EqualTo(heading));
        Assert.That(table.Find(".coach-feedback").TextContent, Does.Contain(explanation));
        Assert.That(table.FindAll(".coach-feedback p"), Has.Count.EqualTo(1));
    }

    [TestCase(true, false)]
    [TestCase(false, false)]
    [TestCase(false, true)]
    public async Task CoachCommentsOnForcedTrailsWhenTheyCostAValueCardOrLeadToASweep(bool sweep, bool ace)
    {
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));
        var seed = Enumerable.Range(0, 1000).First(seed =>
        {
            var random = new Random(seed);
            var game = new Game(2, 1, random);

            for (var turn = 0; turn < 3; turn++)
            {
                game.Play(game.ChooseMove(strategy, new Random(0)));
                game.Play(game.ChooseMove(strategy, random));
            }

            if (game.MoveCandidates is not [{ Kind: MoveKind.Trail } forced] || (ace ? forced.Card.Rank is not 1 : forced.Card.Points is not 0))
            {
                return false;
            }

            game.Play(forced);

            return game.Play(game.ChooseMove(strategy, random)).Sweep == sweep;
        });
        using var context = CreateContext(new Random(seed), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Coach");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);

        for (var turn = 0; turn < 3; turn++)
        {
            table.Find(".move-hint-button").Click();
            await PlayMarkedCoachMoveAsync(table);
        }

        table.Find(".hand-zone .playing-card").Click();
        await table.Find(".trail-button").ClickAsync(new MouseEventArgs());

        if (sweep)
        {
            Assert.That(table.Find(".coach-grade").TextContent, Is.EqualTo("Aj då!"));
            Assert.That(table.Find(".coach-feedback").TextContent, Does.Contain("Ben tog en tabbe. Du hade inget annat drag. Sånt händer ibland."));
        }
        else if (ace)
        {
            Assert.That(table.Find(".coach-grade").TextContent, Is.EqualTo("Synd på esset!"));
            Assert.That(table.Find(".coach-feedback .inline-card").TextContent, Does.StartWith("E"));
        }
        else
        {
            Assert.That(table.FindAll(".coach-feedback p"), Is.Empty);
        }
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
        table.Find("#play-mode").Change("Tips");
        await StartPlayingAsync(table);
        table.Find(playsTen ? ".hand-zone [aria-label='Klöver 10']" : ".hand-zone [aria-label='Hjärter K']").Click();
        table.Find(playsTen ? ".board [aria-label='Hjärter 10']" : ".board [aria-label='Klöver K']").Click();

        var capture = table.Find(".action-panel .primary");
        Assert.That(capture.TextContent, Is.EqualTo(playsTen ? "Ta in inklusive 10♦" : "Ta in"));
        await capture.ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain(playsTen ? "Du tog in 10♥ 10♦ med 10♣" : "Du tog in K♣ med K♥"));
    }

    [Test]
    public async Task CompetitionExplainsWhyTakingOnlyTheBuildIsIncompleteAndDisablesUndo()
    {
        Card[] opening =
        [
            new(Suit.Clubs, 5), new(Suit.Hearts, 11), new(Suit.Clubs, 2), new(Suit.Clubs, 4),
            new(Suit.Diamonds, 6), new(Suit.Spades, 7), new(Suit.Diamonds, 4), new(Suit.Clubs, 1),
            new(Suit.Hearts, 4), new(Suit.Spades, 4), new(Suit.Hearts, 8), new(Suit.Hearts, 3)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        table.Find(".hand-zone [aria-label='Klöver 5']").Click();
        table.Find(".board [aria-label='Ruter 6']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 11").ClickAsync(new MouseEventArgs());
        table.Find(".hand-zone [aria-label='Ruter 4']").Click();
        table.Find(".board [aria-label='Spader 7']").Click();
        await table.FindAll(".action-panel .secondary").Single(button => button.TextContent == "Bygg till 2 × 11").ClickAsync(new MouseEventArgs());

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label='Hjärter Kn']"), table.Find(".board .build-card"));

        Assert.That(table.Find(".has-capture-warning > p").TextContent, Does.Contain("Fler kort måste tas in."));
        Assert.That(table.FindAll(".undo-move, #game-actions .primary"), Is.Empty);
        table.Find(".board [aria-label='Hjärter 8']").Click();
        table.Find(".board [aria-label='Hjärter 3']").Click();

        Assert.That(table.FindAll(".has-capture-warning"), Is.Empty);
        await table.Find("#game-actions .primary").ClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du tog in"));
        Assert.That(table.FindAll(".undo-move"), Is.Empty);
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
        table.Find("#play-mode").Change("Tips");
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
        var opponent = PlayerStrategies.Create("Nybörjare", 2, null);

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
        table.Find("#play-mode").Change("Tips");
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);

        for (var index = 0; index < 4; index++)
        {
            foreach (var card in table.FindAll(".hand-zone button.playing-card"))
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

        Assert.That(table.FindAll(".hand-zone button.playing-card"), Has.Count.EqualTo(4));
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

        Assert.That(table.FindAll("#strategy-1 option").Select(option => option.TextContent), Is.EqualTo(new[] { "Stormästare", "Mästare", "Nybörjare", "Fuskare", "Tränad" }));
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
        lab.Find("#training-start").Change("Grandmaster");
        Assert.That(lab.FindAll(".before-weight"), Is.Empty);

        await lab.FindAll(".lab-actions button").Single(button => button.TextContent == "Träna strategi").ClickAsync(new MouseEventArgs());

        Assert.That(lab.Find(".lab-grid .lab-table tbody th").TextContent, Is.EqualTo("Validering mot Stormästare (gen. 1)"));
        Assert.That(lab.Find(".parameter-list thead").TextContent, Does.Contain("Före träning").And.Contain("Aktuellt"));
        var numbers = new System.Globalization.NumberFormatInfo { NumberDecimalSeparator = "," };
        var startingWeights = PlayerStrategies.OptimizedFor(3).Values().Select(value => value.ToString("R", numbers));
        Assert.That(lab.FindAll(".before-weight").Select(cell => cell.GetAttribute("title")), Is.EqualTo(startingWeights));
        var trained = new GeneticOptimizer(3, 4, 202).Step().Parameters.Values();
        Assert.That(lab.FindAll(".parameter-list input").Select(input => double.Parse(input.GetAttribute("value")!, System.Globalization.CultureInfo.InvariantCulture)), Is.EqualTo(trained));

        lab.Find("#training-players").Change("4");
        lab.Find("#card-weight").Change("11.5");

        Assert.That(lab.FindAll(".before-weight").Select(cell => cell.GetAttribute("title")), Is.EqualTo(startingWeights));
        Assert.That(lab.Find(".parameter-list").ParentElement!.TextContent, Does.Contain("Stormästare för 3 spelare"));
        Assert.That(lab.Find("#card-weight").GetAttribute("value"), Is.EqualTo("11.5"));
    }

    [Test]
    public async Task StrategyLabUsesAndValidatesTheHighlightedGeneration()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#training-deals").Change("4");
        lab.Find("#training-seed").Change("202");
        lab.Find("#training-generations").Change("3");
        var optimizer = new GeneticOptimizer(2, 4, 202);
        var generations = Enumerable.Range(1, 3).Select(_ => optimizer.Step()).ToArray();
        var expected = generations
            .OrderByDescending(result => result.Evaluation.WinRate)
            .ThenByDescending(result => result.Evaluation.AverageMargin)
            .First();
        Assert.That(expected.Parameters, Is.Not.EqualTo(generations[^1].Parameters));

        await lab.FindAll(".lab-actions button").Single(button => button.TextContent == "Träna strategi").ClickAsync(new MouseEventArgs());

        var marked = lab.FindAll(".lab-grid .lab-table .best-generation");
        Assert.That(marked, Has.Count.EqualTo(1));
        Assert.That(marked[0].QuerySelector("th")?.TextContent, Does.Contain($"Generation {expected.Generation}"));
        var star = marked[0].QuerySelector(".best-generation-star");
        Assert.That(star?.TextContent, Is.EqualTo("★"));
        Assert.That(star?.GetAttribute("aria-label"), Is.EqualTo("Bäst hittills"));
        var numbers = new System.Globalization.NumberFormatInfo { PercentDecimalSeparator = "," };
        Assert.That(lab.FindAll(".lab-grid .lab-table thead th")[4].TextContent, Is.EqualTo("Vinstandel"));
        Assert.That(marked[0].QuerySelectorAll("td")[3].TextContent, Is.EqualTo(expected.Evaluation.WinRate.ToString("P1", numbers)));

        var validation = lab.Find(".lab-grid .lab-table tbody tr");
        var grandmaster = PlayerStrategies.Create(PlayerStrategies.Grandmaster, 2, null);
        var expectedValidation = StrategyTournament.Evaluate(new WeightedStrategy(expected.Parameters), grandmaster, 2, 8, 202 ^ 0x5EED);
        Assert.That(validation.QuerySelector("th")?.TextContent, Is.EqualTo($"Validering mot Stormästare (gen. {expected.Generation})"));
        Assert.That(validation.QuerySelectorAll("td")[3].TextContent, Is.EqualTo(expectedValidation.WinRate.ToString("P1", numbers)));
        Assert.That(lab.FindAll(".parameter-list input").Select(input => double.Parse(input.GetAttribute("value")!, System.Globalization.CultureInfo.InvariantCulture)), Is.EqualTo(expected.Parameters.Values()));

        await lab.FindAll(".parameter-actions button").Single(button => button.TextContent == "Exportera JSON").ClickAsync(new MouseEventArgs());

        var exported = context.JSInterop.Invocations.Single(call => call.Identifier == "byggkasino.download").Arguments[1];
        Assert.That(StrategyFile.Read((string)exported!), Is.EqualTo(expected.Parameters));
    }

    [Test]
    public async Task StrategyLabTrainsAndValidatesOnFullMatchesWhenSelected()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#training-format").Change("Matches");
        lab.Find("#training-deals").Change("4");
        lab.Find("#training-seed").Change("202");
        lab.Find("#training-generations").Change("1");
        Assert.That(lab.Find("#training-deals").ParentElement!.TextContent.Trim(), Is.EqualTo("Partier per plats"));

        await lab.FindAll(".lab-actions button").Single(button => button.TextContent == "Träna strategi").ClickAsync(new MouseEventArgs());

        var table = lab.Find(".lab-grid .lab-table");
        Assert.That(table.QuerySelector("thead")?.TextContent, Does.Contain("Partier").And.Contain("Poäng/parti"));
        var rows = table.QuerySelectorAll("tbody tr");
        Assert.That(rows.Select(row => row.QuerySelectorAll("td")[2].TextContent), Is.EqualTo(new[] { "16", "8" }));
        Assert.That(rows.Select(row => row.QuerySelectorAll("td")[1].TextContent), Is.EqualTo(new[] { "0", "0" }));
        lab.Find("#training-format").Change("Deals");
        Assert.That(lab.Find(".lab-grid .lab-table thead").TextContent, Does.Contain("Poäng/parti"));
    }

    [Test]
    public void StrategyLabShowsTheSelectedWeightsAndKeepsEditsWhenSwitching()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#training-players").Change("3");
        Assert.That(DisplayedWeights(), Is.EqualTo(PlayerStrategies.OptimizedFor(3).Values()));

        lab.Find("#training-start").Change("Master");
        Assert.That(DisplayedWeights(), Is.EqualTo(PlayerStrategies.Tactical.Values()));
        lab.Find("#training-start").Change("Beginner");
        Assert.That(DisplayedWeights(), Is.EqualTo(PlayerStrategies.Greedy.Values()));
        lab.Find("#training-start").Change("Zero");
        Assert.That(DisplayedWeights(), Is.EqualTo(new double[9]));

        lab.Find("#card-weight").Change("0.25");
        var edited = new double[] { 0.25, 0, 0, 0, 0, 0, 0, 0, 0 };
        Assert.That(DisplayedWeights(), Is.EqualTo(edited));
        lab.Find("#training-start").Change("Zero");
        Assert.That(DisplayedWeights(), Is.EqualTo(new double[9]));
        lab.Find("#training-start").Change("Current");
        Assert.That(DisplayedWeights(), Is.EqualTo(edited));

        double[] DisplayedWeights() => lab.FindAll(".parameter-list input")
            .Select(input => double.Parse(input.GetAttribute("value")!, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    }

    [TestCase("Master")]
    [TestCase("Beginner")]
    [TestCase("Current")]
    [TestCase("Zero")]
    public async Task StrategyLabTrainsFromTheSelectedStartingWeights(string start)
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#training-deals").Change("4");
        lab.Find("#training-seed").Change("202");
        lab.Find("#training-generations").Change("1");
        lab.Find("#card-weight").Change("12");
        lab.Find("#training-start").Change(start);
        var parameters = start switch
        {
            "Master" => PlayerStrategies.Tactical,
            "Beginner" => PlayerStrategies.Greedy,
            "Current" => PlayerStrategies.OptimizedFor(2) with { Card = 12 },
            _ => StrategyParameters.FromValues(new double[9])
        };

        await lab.FindAll(".lab-actions button").Single(button => button.TextContent == "Träna strategi").ClickAsync(new MouseEventArgs());

        var numbers = new System.Globalization.NumberFormatInfo { NumberDecimalSeparator = "," };
        Assert.That(lab.FindAll(".before-weight").Select(cell => cell.GetAttribute("title")), Is.EqualTo(parameters.Values().Select(value => value.ToString("R", numbers))));
        var trained = new GeneticOptimizer(2, 4, 202, parameters).Step().Parameters.Values();
        Assert.That(lab.FindAll(".parameter-list input").Select(input => double.Parse(input.GetAttribute("value")!, System.Globalization.CultureInfo.InvariantCulture)), Is.EqualTo(trained));
    }

    [Test]
    public async Task StrategyLabComparesZeroWeightsWhenSelectedEvenWithAnEditedStrategy()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#training-deals").Change("24");
        lab.Find("#training-seed").Change("42");
        lab.Find("#card-weight").Change("12");
        lab.Find("#training-start").Change("Zero");

        await lab.FindAll(".lab-actions button").Single(button => button.TextContent == "Jämför strategier").ClickAsync(new MouseEventArgs());

        var zero = new WeightedStrategy(StrategyParameters.FromValues(new double[9]));
        var grandmaster = PlayerStrategies.OptimizedFor(2);
        StrategyParameters[] opponents = [grandmaster, PlayerStrategies.Tactical, PlayerStrategies.Greedy, grandmaster with { Card = 12 }];
        var expected = opponents.Select(parameters => StrategyTournament.Evaluate(zero, new WeightedStrategy(parameters), 2, 24, 42));
        var rows = lab.FindAll(".lab-grid .lab-table tbody tr");
        Assert.That(rows.Select(row => row.QuerySelector("th")?.TextContent), Is.EqualTo(new[] { "Alla vikter 0 mot Stormästare", "Alla vikter 0 mot Mästare", "Alla vikter 0 mot Nybörjare", "Alla vikter 0 mot Aktuella vikter" }));
        Assert.That(rows.Select(row => row.QuerySelectorAll("td").Take(3).Select(cell => cell.TextContent)), Is.EqualTo(expected.Select(result => new[] { result.Wins.ToString(), result.Ties.ToString(), result.Deals.ToString() })));
    }

    [Test]
    public async Task StrategyLabComparesAgainstEveryOtherOptionWithoutAnEditedStrategy()
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find("#training-deals").Change("4");
        lab.Find("#training-seed").Change("42");

        await lab.FindAll(".lab-actions button").Single(button => button.TextContent == "Jämför strategier").ClickAsync(new MouseEventArgs());

        var labels = lab.FindAll(".lab-grid .lab-table tbody th").Select(cell => cell.TextContent);
        Assert.That(labels, Is.EqualTo(new[] { "Stormästare mot Mästare", "Stormästare mot Nybörjare", "Stormästare mot Alla vikter 0" }));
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

    [TestCase("otter", false)]
    [TestCase("robot", true)]
    public async Task PlayersCanChooseAnAvatarAndKeepItAfterReopening(string avatar, bool figure)
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        var defaults = table.FindAll(".score-avatar").Select(portrait => portrait.GetAttribute("style")).ToArray();
        var choice = $"input[name='avatar-0'][value='{avatar}']";

        Assert.That(defaults.Distinct().Count(), Is.EqualTo(2));
        Assert.That(table.FindAll(".score-avatar.figure-avatar"), Has.Count.EqualTo(1));
        table.Find(choice).Change(avatar);
        var selected = table.FindAll(".score-avatar")[0].GetAttribute("style");

        Assert.That(selected, Is.Not.EqualTo(defaults[0]));
        Assert.That(table.FindAll(".score-avatar")[0].ClassList.Contains("figure-avatar"), Is.EqualTo(figure));
        Assert.That(table.FindAll(".score-avatar")[1].GetAttribute("style"), Is.EqualTo(defaults[1]));
        var saved = context.JSInterop.Invocations.Single(call => call.Identifier == "byggkasino.save");
        Assert.That(saved.Arguments, Is.EqualTo(new[] { "avatar-0", avatar }));

        using var reopened = CreateContext(new Random(0), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        reopened.JSInterop.Setup<string?>("byggkasino.get", "avatar-0").SetResult(avatar);
        var restoredTable = reopened.Render<GameTable>();
        Assert.That(restoredTable.Find("input[name='avatar-0'][checked]").GetAttribute("value"), Is.EqualTo(avatar));
        restoredTable.Find("input[name='avatar-0'][value='']").Change("");
        Assert.That(restoredTable.Find(".score-avatar").GetAttribute("style"), Is.EqualTo(defaults[0]));
        restoredTable.Find(choice).Change(avatar);

        await StartPlayingAsync(restoredTable);

        Assert.That(restoredTable.Find(".turn-heading .avatar").GetAttribute("style"), Is.EqualTo(selected));
        Assert.That(restoredTable.Find(".score-row.active .score-avatar").GetAttribute("style"), Is.EqualTo(selected));
    }

    [Test]
    public void ComputerNamesFollowTheNumberOfHumanPlayersAndRespectSavedNames()
    {
        using var context = CreateContext();
        context.JSInterop.Setup<string?>("byggkasino.get", "name-1").SetResult("Kim");
        var table = context.Render<GameTable>();
        table.Find("#player-count").Change("4");

        Assert.That(table.FindAll(".score-name strong").Select(name => name.TextContent), Is.EqualTo(new[] { "Du", "Kim", "Mary", "Joe" }));
        Assert.That(table.FindAll(".opponent-name input").Select(input => input.GetAttribute("placeholder")), Is.EqualTo(new[] { "Du", "Ben", "Mary", "Joe" }));
        Assert.That(table.FindAll(".opponent-name label").Select(label => label.TextContent), Is.EqualTo(new[] { "Spelare 1", "Datorspelare 1", "Datorspelare 2", "Datorspelare 3" }));

        table.Find("#human-count").Change("0");

        Assert.That(table.FindAll(".score-name strong").Select(name => name.TextContent), Is.EqualTo(new[] { "Ben", "Kim", "Joe", "Alex" }));
        Assert.That(table.FindAll(".opponent-name input").Select(input => input.GetAttribute("placeholder")), Is.EqualTo(new[] { "Ben", "Mary", "Joe", "Alex" }));
        Assert.That(table.FindAll(".opponent-name label").Select(label => label.TextContent), Is.EqualTo(new[] { "Datorspelare 1", "Datorspelare 2", "Datorspelare 3", "Datorspelare 4" }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task StrategyLabSimulatesAllSelectedStrategiesInTheSameTournament(bool singleDeals)
    {
        using var context = CreateContext();
        var lab = context.Render<StrategyLab>();
        lab.Find(".strategy-choices input[value='Nybörjare']").Change(true);
        lab.Find(".strategy-choices input[value='Fuskare']").Change(true);
        if (singleDeals)
        {
            lab.Find("#simulation-format").Change("Deals");
        }

        lab.Find("#simulation-matches").Change("1");
        lab.Find("#simulation-seed").Change("615");

        await lab.Find("#simulate").ClickAsync(new MouseEventArgs());

        Assert.That(lab.FindAll(".strategy-choices input").Select(input => input.GetAttribute("value")), Is.EqualTo(new[] { "Stormästare", "Mästare", "Nybörjare", "Fuskare" }));
        Assert.That(lab.FindAll(".strategy-tournament tbody th").Select(cell => cell.TextContent), Is.EquivalentTo(new[] { "Stormästare", "Mästare", "Nybörjare", "Fuskare" }));
        var resultHeading = lab.Find(".strategy-tournament thead").TextContent;
        Assert.That(resultHeading, Does.Contain(singleDeals ? "Poäng/giv" : "Poäng/parti"));
        Assert.That(resultHeading.Contains("Lika"), Is.EqualTo(singleDeals));
        Assert.That(lab.Find(".strategy-tournament").TextContent, Does.Contain("Slumpfrö 615").And.Contain("Klart."));
    }

    [Test]
    public void TheGameSpeedDefaultsToNormal()
    {
        using var context = CreateContext();
        var table = context.Render<GameTable>();
        var controls = table.Find(".speed-control");

        Assert.That(controls.QuerySelectorAll("label").Select(label => label.TextContent.Trim()), Is.EqualTo(new[] { "Långsam", "Normal", "Snabb", "Direkt" }));
        Assert.That(controls.QuerySelector("input[checked]")?.GetAttribute("value"), Is.EqualTo("Normal"));
    }

    [TestCase("Slow")]
    [TestCase("Normal")]
    [TestCase("Fast")]
    [TestCase("Direct")]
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
    public async Task DirectSpeedFinishesAComputerOnlyDealWithoutWaitingForPreviews()
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();
        table.Find("#human-count").Change("0");
        table.Find(".speed-control input[value='Direct']").Change("Direct");

        await StartPlayingAsync(table).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.That(table.FindAll(".computer-move"), Has.Count.EqualTo(2));
        Assert.That(table.FindAll(".board .computer-played-card"), Is.Empty);
    }

    [Test]
    public async Task OnlyOneHumanCanPlayAndCanLayOutTheSelectedCard()
    {
        using var context = CreateContext(new Random(FindOpeningWithoutCapture()));
        var table = context.Render<GameTable>();
        Assert.That(table.FindAll("#human-count option").Select(option => option.GetAttribute("value")), Is.EqualTo(new[] { "0", "1" }));
        await StartPlayingAsync(table);
        Assert.That(table.FindAll(".hand-zone button.playing-card"), Has.Count.EqualTo(4));
        table.Find(".hand-zone button.playing-card").Click();
        await table.Find(".trail-button").ClickAsync(new MouseEventArgs());

        Assert.That(table.FindAll(".hand-zone button.playing-card"), Has.Count.EqualTo(3));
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
        Assert.That(table.FindAll(".hand-zone button.playing-card"), Has.Count.EqualTo(4));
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
        table.Find("#play-mode").Change("Tips");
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

    [TestCase("Coach", true)]
    [TestCase("Tips", true)]
    [TestCase("Competition", false)]
    public async Task DoubleClickingALayableCardOnlyPlaysItInModesWithAssistance(string mode, bool plays)
    {
        using var context = CreateContext(new Random(FindOpeningWithoutCapture()));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change(mode);
        table.Find(".speed-control input[value='Fast']").Change("Fast");
        await StartPlayingAsync(table);
        var card = table.Find(".hand-zone .playing-card");
        var label = card.QuerySelector(".card-corner")!.TextContent + card.QuerySelector("strong")!.TextContent;

        card.Click();
        card.Click();
        await card.DoubleClickAsync(new MouseEventArgs());

        Assert.That(table.Find(".history-list").TextContent.Contains($"Du lade ut {label}"), Is.EqualTo(plays));
        Assert.That(table.FindAll(".hand-zone button.playing-card"), Has.Count.EqualTo(plays ? 3 : 4));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task UndoRestoresTheTableBeforeTheHumanMove(bool computerHasFinished)
    {
        using var context = CreateContext(new Random(1453));
        var table = context.Render<GameTable>();
        table.Find("#play-mode").Change("Tips");
        await StartPlayingAsync(table);
        var hand = table.FindAll(".hand-zone .playing-card").Select(card => card.GetAttribute("aria-label")).ToArray();
        var board = table.FindAll(".board .playing-card").Select(card => card.GetAttribute("aria-label")).ToArray();
        var history = table.Find(".history-list").TextContent;
        table.Find(".hand-zone .playing-card").Click();
        var play = table.Find(".trail-button").ClickAsync(new MouseEventArgs());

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
        table.Find("#play-mode").Change("Tips");
        await StartPlayingAsync(table);
        var boardBefore = table.FindAll(".board > .playing-card").Select(card => card.TextContent).ToArray();

        table.FindAll(".hand-zone button.playing-card").Single(card => card.QuerySelector(".card-corner")!.TextContent + card.QuerySelector("strong")!.TextContent == capturedWith.ToString()).Click();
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
    public async Task CompetitionCompletesDroppedBuildsWithTheRequiredTableCards(bool hasAlternative)
    {
        Card[] opening =
        [
            new(Suit.Hearts, 4), new(Suit.Clubs, 12), new(Suit.Hearts, 5), new(Suit.Spades, 5),
            new(Suit.Diamonds, 3), new(Suit.Diamonds, 2), new(Suit.Hearts, 2), new(Suit.Hearts, 3),
            new(Suit.Clubs, 5), new(Suit.Diamonds, 5), new(Suit.Spades, 3), hasAlternative ? new(Suit.Clubs, 3) : new(Suit.Diamonds, 13)
        ];
        using var context = CreateContext(new OpeningDeckRandom(opening), _ => new OpeningDraw(1, [[new(0, new Card(Suit.Clubs, 2)), new(1, new Card(Suit.Clubs, 1))]]));
        var table = context.Render<GameTable>();
        table.Find(".speed-control input[value='Direct']").Change("Direct");
        await StartPlayingAsync(table);

        await DropOnEntryAsync(table, table.Find(".hand-zone [aria-label='Hjärter 4']"), table.Find(".board [aria-label='Ruter 3']"));

        if (hasAlternative)
        {
            Assert.That(table.Find(".history-list").TextContent, Does.Not.Contain("Du byggde"));
            var alternatives = table.FindAll(".action-panel button").Where(button => button.TextContent.Contains("Bygg till 12 inklusive")).ToArray();
            Assert.That(alternatives, Has.Length.EqualTo(2));
            await alternatives[0].ClickAsync(new MouseEventArgs());
        }

        Assert.That(table.Find(".history-list").TextContent, Does.Contain("Du byggde till 12 med 3♦ 2♦ 3♠ 4♥"));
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
        table.Find("#play-mode").Change("Tips");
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
        table.Find("#play-mode").Change("Tips");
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
            Assert.That(table.FindAll(".hand-zone button.playing-card"), Is.Empty);
            var hand = table.FindAll(".hand-zone .playing-card").Select(card => card.QuerySelector(".card-corner")!.TextContent + card.QuerySelector("strong")!.TextContent);
            Assert.That(hand, Is.EquivalentTo(game.Deal.Hand(0).Select(card => card.ToString())));
        });
        await openingTurns;
        table.Find(".hand-zone .playing-card").Click();

        var displayedMoves = table.FindAll(".computer-move");
        Assert.That(displayedMoves, Has.Count.EqualTo(2));

        string[] names = ["Du", "Ben", "Mary"];

        for (var index = 0; index < displayedMoves.Count; index++)
        {
            var result = computerMoves[index];
            var displayedMove = displayedMoves[index];
            Assert.That(displayedMove.QuerySelector(".computer-move-heading strong")!.TextContent, Is.EqualTo(names[result.Player]));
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

    private static Task PlayMarkedCoachMoveAsync(IRenderedComponent<GameTable> table)
    {
        var suggestion = table.Find(".coach-hint").TextContent;
        var boardEntries = table.FindAll(".board .hinted").Select(entry => entry.GetAttribute("data-board-entry")).ToArray();
        table.Find(".hand-zone .hinted").Click();

        foreach (var index in boardEntries)
        {
            table.Find($".board [data-board-entry='{index}']").Click();
        }

        var button = table.FindAll("#game-actions button").Single(button => button.TextContent switch
        {
            "Ta in" => suggestion.Contains("Ta in "),
            "Lägg ut" => suggestion.Contains("Lägg ut "),
            var label => label.StartsWith("Bygg till ") && suggestion.Contains($"{label} med ")
        });

        return button.ClickAsync(new MouseEventArgs());
    }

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
