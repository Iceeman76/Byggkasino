using Byggkasino.Strategies;
using Byggkasino.Training;
using NUnit.Framework;

namespace Byggkasino.Tests;

public sealed class WeightedStrategyTests
{
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void GrandmasterTakesASweepInsteadOfBuildingThreeSevens(int players)
    {
        var seven = new Card(Suit.Spades, 7);
        var cover = new Card(Suit.Clubs, 7);
        TableEntry[] table =
        [
            TableEntry.Loose(new Card(Suit.Diamonds, 3)),
            TableEntry.Loose(new Card(Suit.Spades, 4)),
            TableEntry.Loose(new Card(Suit.Spades, 1)),
            TableEntry.Loose(new Card(Suit.Hearts, 6))
        ];
        var moves = new MoveRules(table, [seven, cover], 0, players is 4).CandidateMoves().ToArray();
        var unseen = Card.Deck.Where(card => card.Rank is >= 8 and <= 13).ToArray();
        var context = new StrategyContext(table, moves, unseen, (players - 1) * 2, false, false) { CurrentPlayer = 0, NextPlayer = 1, NextPlayerHandSize = 2 };
        var build = new Move(seven, MoveKind.Build, 0b1111, 7);
        var sweep = new Move(seven, MoveKind.Capture, 0b1111);

        Assert.That(moves, Does.Contain(build).And.Contain(sweep));
        Assert.That(PlayerStrategies.Create(PlayerStrategies.Grandmaster, players, null).ChooseMove(context, new Random(0)), Is.EqualTo(sweep));
    }

    [Test]
    public void GrandmasterIncludesTheLooseSevenWhenBothBuildsCanBeTakenByAnAce()
    {
        var ace = new Card(Suit.Hearts, 1);
        var cover = new Card(Suit.Clubs, 7);
        TableEntry[] table = [TableEntry.Loose(new Card(Suit.Spades, 6)), TableEntry.Loose(new Card(Suit.Hearts, 7))];
        var moves = new MoveRules(table, [ace, cover], 0, false).CandidateMoves().ToArray();
        Card[] unseen = [new(Suit.Clubs, 1), .. Card.Deck.Where(card => card.Rank is >= 2 and <= 5).Take(13)];
        var context = new StrategyContext(table, moves, unseen, 2, false, false) { CurrentPlayer = 0, NextPlayer = 1, NextPlayerHandSize = 2 };
        var strategy = PlayerStrategies.Create(PlayerStrategies.Grandmaster, 2, null);
        var singleBuild = new Move(ace, MoveKind.Build, 0b01, 7);
        var doubleBuild = new Move(ace, MoveKind.Build, 0b11, 7);

        Assert.That(moves, Does.Contain(singleBuild).And.Contain(doubleBuild));
        Assert.That(strategy.ChooseMove(context, new Random(0)), Is.EqualTo(doubleBuild));
    }

    [Test]
    public void CardCountingLooksForSweepsOnlyInTheNextPlayersPossibleHand()
    {
        var seven = new Move(new Card(Suit.Spades, 7), MoveKind.Trail);
        var eight = new Move(new Card(Suit.Spades, 8), MoveKind.Trail);
        Card[] unseen = [new(Suit.Clubs, 7), new(Suit.Diamonds, 7), new(Suit.Hearts, 8), new(Suit.Clubs, 3)];
        var context = new StrategyContext([], [seven, eight], unseen, 3, false, false)
        {
            CurrentPlayer = 0,
            NextPlayer = 1,
            NextPlayerHandSize = 1,
            KnownCoverValues = [0, 0, 1 << 7, 1 << 7]
        };
        var parameters = PlayerStrategies.OptimizedFor(4) with { Risk = 0, Retain = 0, OpponentSweep = 8 };

        var strategy = new WeightedStrategy(parameters);
        Assert.That(strategy.ChooseMove(context with { KnownCoverValues = [] }, new Random(0)), Is.EqualTo(eight));
        Assert.That(strategy.ChooseMove(context, new Random(0)), Is.EqualTo(seven));
    }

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
        var strategy = PlayerStrategies.Create("Stormästare", 2, null);
        var captureBothTwos = new Move(two, MoveKind.Capture, 0b101);

        Assert.That(moves, Does.Contain(captureBothTwos));
        Assert.That(strategy.ChooseMove(context, new Random(1)), Is.EqualTo(captureBothTwos));
    }

    [Test]
    public void StrategyMustCaptureEvenWhenItWouldLeaveASweep()
    {
        var queen = new Card(Suit.Clubs, 12);
        TableEntry[] table =
        [
            new([new(Suit.Diamonds, 4), new(Suit.Clubs, 9), new(Suit.Spades, 13)], 13, 2, 0, 0),
            TableEntry.Loose(new Card(Suit.Hearts, 12)),
            TableEntry.Loose(new Card(Suit.Diamonds, 9)),
            TableEntry.Loose(new Card(Suit.Hearts, 3))
        ];
        var rules = new MoveRules(table, [queen], 1, false);
        var moves = rules.CandidateMoves().ToArray();
        var context = new StrategyContext(table, moves, [new Card(Suit.Hearts, 13)], 1, false, false) { CurrentPlayer = 1, NextPlayer = 0 };
        var strategy = PlayerStrategies.Create("Stormästare", 2, null);
        var captureBothGroups = new Move(queen, MoveKind.Capture, 0b1110);

        Assert.That(rules.MatchingMoves(queen, 0b1100), Is.Empty);
        Assert.That(rules.MatchingMoves(queen, captureBothGroups.Selection), Does.Contain(captureBothGroups));
        Assert.That(moves.Where(move => move.Kind is MoveKind.Capture), Is.EqualTo(new[] { captureBothGroups }));
        Assert.That(strategy.ChooseMove(context, new Random(1)), Is.EqualTo(captureBothGroups));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void StrategyCanChooseBetweenCapturingAndExtendingABuild(int owner)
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
        Assert.That(moves, Does.Contain(new Move(four, MoveKind.Trail)).And.Not.Contain(new Move(ten, MoveKind.Trail)));
        Assert.That(strategy.ChooseMove(context, new Random(1)), Is.EqualTo(owner is 0 ? extension : capture));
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
        Assert.That(PlayerStrategies.Create("Mästare", 3, null).ChooseMove(context, new Random(1)), Is.EqualTo(expected));
    }

    [Test]
    public void SavedStrategiesWithoutTheNewWeightUseTheDefault()
    {
        const string legacy = """{"card":0.5,"spade":0.5,"special":1,"sweep":1,"build":1,"risk":1,"retain":1,"endgame":1}""";
        var strategy = StrategyFile.Read(legacy);

        Assert.That(strategy.OpponentSweep, Is.EqualTo(8));
        Assert.That(StrategyFile.Read(StrategyFile.Write(strategy with { OpponentSweep = 0 })).OpponentSweep, Is.Zero);
    }

}
