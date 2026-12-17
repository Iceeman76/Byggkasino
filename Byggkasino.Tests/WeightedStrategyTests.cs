using Byggkasino.Strategies;
using Byggkasino.Training;
using NUnit.Framework;

namespace Byggkasino.Tests;

public sealed class WeightedStrategyTests
{
    [TestCase(Suit.Spades, 1, 6, 8)]
    [TestCase(Suit.Spades, 2, 7, 8)]
    [TestCase(Suit.Diamonds, 10, 7, 9)]
    public void StrategyCapturesWithAValueCardDespiteSweepRisk(Suit suit, int rank, int firstRank, int secondRank)
    {
        var valueCard = new Card(suit, rank);
        var queen = new Card(Suit.Hearts, 12);
        TableEntry[] table = [TableEntry.Loose(new Card(Suit.Hearts, firstRank)), TableEntry.Loose(new Card(Suit.Clubs, secondRank)), TableEntry.Loose(new Card(Suit.Diamonds, 12))];
        var moves = new MoveRules(table, [valueCard], 1, false).CandidateMoves().ToArray();
        var context = new StrategyContext(table, moves, [queen], 1, false, false) { CurrentPlayer = 1, NextPlayer = 0, NextPlayerHandSize = 1 };
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(2));

        Assert.That(strategy.ChooseMove(context, new Random(1)), Is.EqualTo(new Move(valueCard, MoveKind.Capture, 0b011)));
    }

    [Test]
    public void StrategyCanTrailAnAceWithoutALegalCapture()
    {
        var ace = new Card(Suit.Spades, 1);
        TableEntry[] table = [TableEntry.Loose(new Card(Suit.Diamonds, 12))];
        var moves = new MoveRules(table, [ace], 1, false).CandidateMoves().ToArray();
        var context = new StrategyContext(table, moves, [new Card(Suit.Hearts, 12)], 1, false, false);

        Assert.That(new WeightedStrategy(PlayerStrategies.OptimizedFor(2)).ChooseMove(context, new Random(1)), Is.EqualTo(new Move(ace, MoveKind.Trail)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void StrategyCapturesBothTwosIncludingLillanOnTheLastTurn(bool sideHadLastCapture)
    {
        var two = new Card(Suit.Hearts, 2);
        TableEntry[] table = [TableEntry.Loose(new Card(Suit.Clubs, 2)), TableEntry.Loose(new Card(Suit.Clubs, 7)), TableEntry.Loose(new Card(Suit.Spades, 2))];
        var moves = new MoveRules(table, [two], 1, false).CandidateMoves().ToArray();
        var context = new StrategyContext(table, moves, [], 0, true, sideHadLastCapture);
        var strategy = PlayerStrategies.Create("Optimerad", 2, null);
        var captureBothTwos = new Move(two, MoveKind.Capture, 0b101);

        Assert.That(moves, Does.Contain(captureBothTwos));
        Assert.That(strategy.ChooseMove(context, new Random(1)), Is.EqualTo(captureBothTwos));
    }

    [TestCase(false, MoveKind.Capture, 0b1100UL)]
    [TestCase(true, MoveKind.Trail, 0UL)]
    public void CompleteCaptureControlsWhetherTheComputerCanLeaveAQueen(bool requireCompleteCapture, MoveKind expectedKind, ulong expectedSelection)
    {
        var queen = new Card(Suit.Clubs, 12);
        TableEntry[] table =
        [
            new([new(Suit.Diamonds, 4), new(Suit.Clubs, 9), new(Suit.Spades, 13)], 13, 2, 0, 0),
            TableEntry.Loose(new Card(Suit.Hearts, 12)),
            TableEntry.Loose(new Card(Suit.Diamonds, 9)),
            TableEntry.Loose(new Card(Suit.Hearts, 3))
        ];
        var rules = new MoveRules(table, [queen], 1, false, requireCompleteCapture);
        var moves = rules.CandidateMoves().ToArray();
        var context = new StrategyContext(table, moves, [new Card(Suit.Hearts, 13)], 1, false, false) { CurrentPlayer = 1, NextPlayer = 0 };
        var strategy = PlayerStrategies.Create("Optimerad", 2, null);
        var expected = new Move(queen, expectedKind, expectedSelection);
        var completeCapture = new Move(queen, MoveKind.Capture, 0b1110);

        Assert.That(rules.MatchingMoves(queen, 0b1100).Any(), Is.EqualTo(requireCompleteCapture is false));
        Assert.That(rules.MatchingMoves(queen, completeCapture.Selection), Does.Contain(completeCapture));
        Assert.That(moves, Does.Contain(completeCapture));
        Assert.That(strategy.ChooseMove(context, new Random(1)), Is.EqualTo(expected));
    }

    [TestCase(0, MoveKind.Build)]
    [TestCase(1, MoveKind.Capture)]
    [TestCase(2, MoveKind.Capture)]
    public void StrategyAccountsForTheKnownCoverOfAnOpponentBuild(int owner, MoveKind expected)
    {
        var ten = new Card(Suit.Clubs, 10);
        var four = new Card(Suit.Hearts, 4);
        var build = new TableEntry([new(Suit.Clubs, 4), new(Suit.Spades, 6)], 10, 1, owner, owner);
        TableEntry[] table = [build, TableEntry.Loose(new Card(Suit.Hearts, 6))];
        var moves = new MoveRules(table, [ten, four], 0, false).CandidateMoves().ToArray();
        var extension = new Move(four, MoveKind.Build, 0b11, 10);
        var capture = new Move(ten, MoveKind.Capture, 0b01);
        var unseen = new Card[] { new(Suit.Spades, 10), new(Suit.Clubs, 3), new(Suit.Hearts, 3), new(Suit.Clubs, 5), new(Suit.Diamonds, 5) };
        var context = new StrategyContext(table, moves, unseen, 1, false, false) { CurrentPlayer = 0, NextPlayer = 1 };
        var strategy = new WeightedStrategy(PlayerStrategies.Greedy with { Build = 4, Risk = 1 });

        Assert.That(moves, Does.Contain(extension).And.Contain(capture));
        Assert.That(strategy.ChooseMove(context, new Random(1)), Is.EqualTo(expected == MoveKind.Build ? extension : capture));
    }

    [TestCase(0, 9)]
    [TestCase(2, 4)]
    public void TacticalAvoidsGivingStoranToTheNextPlayersKnownAce(int buildOwner, int expectedRank)
    {
        var four = new Card(Suit.Hearts, 4);
        var nine = new Card(Suit.Clubs, 9);
        var storan = new Card(Suit.Diamonds, 10);
        var ace = new Card(Suit.Spades, 1);
        TableEntry[] table =
        [
            TableEntry.Loose(new Card(Suit.Hearts, 10)),
            TableEntry.Loose(storan),
            new([new(Suit.Clubs, 7), new(Suit.Diamonds, 7)], 14, 1, buildOwner, buildOwner)
        ];
        var moves = new MoveRules(table, [four, nine], 1, false).CandidateMoves().ToArray();
        Card[] unseen = [ace, new(Suit.Hearts, 9), new(Suit.Diamonds, 5), new(Suit.Clubs, 3)];
        var context = new StrategyContext(table, moves, unseen, 2, false, false) { CurrentPlayer = 1, NextPlayer = 0, NextPlayerHandSize = 1 };
        var afterFour = new MoveRules([.. table, TableEntry.Loose(four)], [ace], 0, false);
        var expected = new Move(expectedRank == nine.Rank ? nine : four, MoveKind.Trail);

        Assert.That(afterFour.MatchingMoves(ace, 0b1110), Does.Contain(new Move(ace, MoveKind.Capture, 0b1110)));
        Assert.That(afterFour.MatchingMoves(ace, 0b1111), Is.Empty);
        Assert.That(PlayerStrategies.Create("Taktisk", 3, null).ChooseMove(context, new Random(1)), Is.EqualTo(expected));
    }

    [Test]
    public void SweepAvoidanceCanLeaveBothBuildsOnTheTable()
    {
        var jack = new Card(Suit.Clubs, 11);
        var spare = new Card(Suit.Hearts, 4);
        TableEntry[] table =
        [
            new([new(Suit.Clubs, 5), new(Suit.Spades, 6)], 11, 1, 0, 0),
            new([new(Suit.Diamonds, 4), new(Suit.Clubs, 6)], 10, 1, 1, 1)
        ];
        var moves = new MoveRules(table, [jack, spare], 0, false).CandidateMoves().ToArray();
        var context = new StrategyContext(table, moves, [new(Suit.Spades, 10), new(Suit.Clubs, 3), new(Suit.Hearts, 3)], 1, false, false) { NextPlayer = 1, NextPlayerHandSize = 1 };
        var capture = new Move(jack, MoveKind.Capture, 1);
        var careful = new WeightedStrategy(PlayerStrategies.Greedy with { OpponentSweep = 8 });

        Assert.That(new WeightedStrategy(PlayerStrategies.Greedy).ChooseMove(context, new Random(1)), Is.EqualTo(capture));
        Assert.That(careful.ChooseMove(context, new Random(1)), Is.EqualTo(new Move(spare, MoveKind.Trail)));
        Assert.That(careful.ChooseMove(context with { LegalMoves = [capture] }, new Random(1)), Is.EqualTo(capture));

        var blockedTable = table.Append(TableEntry.Loose(new Card(Suit.Diamonds, 3))).ToArray();
        Assert.That(careful.ChooseMove(context with { Table = blockedTable }, new Random(1)), Is.EqualTo(capture));
        Assert.That(careful.ChooseMove(context with { LastTurn = true }, new Random(1)), Is.EqualTo(capture));
    }

    [Test]
    public void SpadeWeightCanMakeCapturingTwoSpadesWorthLeavingAnAceSweep()
    {
        var king = new Card(Suit.Clubs, 13);
        Card[] board = [new(Suit.Diamonds, 8), new(Suit.Spades, 4), new(Suit.Diamonds, 6), new(Suit.Spades, 9)];
        var table = board.Select(TableEntry.Loose).ToArray();
        var moves = new MoveRules(table, [king], 1, false).CandidateMoves().ToArray();
        Card[] unseen = [new(Suit.Hearts, 1), new(Suit.Clubs, 3), new(Suit.Hearts, 5), new(Suit.Clubs, 7)];
        var context = new StrategyContext(table, moves, unseen, 1, false, false) { NextPlayer = 0, NextPlayerHandSize = 1 };
        var capture = new Move(king, MoveKind.Capture, 0b1010);
        var cautious = PlayerStrategies.OptimizedFor(2) with { OpponentSweep = 8 };

        Assert.That(PlayerStrategies.Create("Direkt", 2, null).ChooseMove(context, new Random(1)), Is.EqualTo(capture));
        Assert.That(PlayerStrategies.Create("Optimerad", 2, null).ChooseMove(context, new Random(1)), Is.EqualTo(capture));
        Assert.That(new WeightedStrategy(cautious).ChooseMove(context, new Random(1)), Is.EqualTo(new Move(king, MoveKind.Trail)));
        Assert.That(new WeightedStrategy(cautious with { Spade = 1 }).ChooseMove(context, new Random(1)), Is.EqualTo(capture));
    }

    [Test]
    public void SavedStrategiesWithoutTheNewWeightUseTheDefault()
    {
        const string legacy = """{"card":0.5,"spade":0.5,"special":1,"sweep":1,"build":1,"risk":1,"retain":1,"endgame":1}""";
        var strategy = StrategyFile.Read(legacy);

        Assert.That(strategy.OpponentSweep, Is.EqualTo(8));
        Assert.That(StrategyFile.Read(StrategyFile.Write(strategy with { OpponentSweep = 0 })).OpponentSweep, Is.Zero);
    }

    [Test]
    public void SweepAvoidanceConsidersAnOpponentsQueenAgainstADoubleSix()
    {
        var jack = new Card(Suit.Clubs, 11);
        var spare = new Card(Suit.Hearts, 4);
        var queen = new Card(Suit.Hearts, 12);
        TableEntry[] table =
        [
            new([new(Suit.Clubs, 5), new(Suit.Diamonds, 6)], 11, 1, 0, 0),
            new([new(Suit.Clubs, 6), new(Suit.Spades, 6)], 6, 2, 2, 2)
        ];
        var moves = new MoveRules(table, [jack, spare], 0, false).CandidateMoves().ToArray();
        var context = new StrategyContext(table, moves, [queen], 1, false, false) { NextPlayer = 1, NextPlayerHandSize = 1 };
        var strategy = new WeightedStrategy(PlayerStrategies.Greedy with { OpponentSweep = 8 });

        Assert.That(strategy.ChooseMove(context, new Random(1)), Is.EqualTo(new Move(spare, MoveKind.Trail)));
    }
}
