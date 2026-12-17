using NUnit.Framework;

namespace Byggkasino.Tests;

public sealed class MoveRulesTests
{
    [Test]
    public void AceCanCaptureItsBuildAndSevenPlusFivePlusTwo()
    {
        var ace = new Card(Suit.Clubs, 1);
        var build = new TableEntry([new(Suit.Clubs, 13), new(Suit.Hearts, 1)], 14, 1, 0, 0);
        var rules = new MoveRules([Loose(10, Suit.Spades), Loose(7), build, Loose(5, Suit.Spades), Loose(2)], [ace], 0, false);
        var capture = new Move(ace, MoveKind.Capture, 0b11110);

        Assert.That(rules.MatchingMoves(ace, capture.Selection), Is.EqualTo(new[] { capture }));
        Assert.That(rules.CandidateMoves(), Does.Contain(capture));
    }

    [Test]
    public void CaptureCanCombineDisjointGroupsAndMatchingBuild()
    {
        var played = new Card(Suit.Hearts, 7);
        var build = new TableEntry([new(Suit.Clubs, 2), new(Suit.Clubs, 5)], 7, 1, 1, 1);
        var rules = new MoveRules([Loose(7), Loose(3), Loose(4), Loose(4, Suit.Diamonds), build], [played], 0, false);

        Assert.That(rules.MatchingMoves(played, 0b10111).Single().Kind, Is.EqualTo(MoveKind.Capture));
        Assert.That(rules.MatchingMoves(played, 0b11111), Is.Empty);
        Assert.That(rules.MatchingMoves(new Card(Suit.Spades, 7), 0b10111), Is.Empty);
    }

    [Test]
    public void CompleteCaptureLetsPlayersChooseBetweenOverlappingGroups()
    {
        var seven = new Card(Suit.Hearts, 7);
        var build = new TableEntry([new(Suit.Clubs, 2), new(Suit.Clubs, 5)], 7, 1, 1, 1);
        var rules = new MoveRules([Loose(7), Loose(3), Loose(4), Loose(4, Suit.Diamonds), build], [seven], 0, false, requireCompleteCapture: true);
        Move[] expected = [new(seven, MoveKind.Capture, 0b10111), new(seven, MoveKind.Capture, 0b11011)];

        Assert.That(rules.CandidateMoves().Where(move => move.Kind is MoveKind.Capture), Is.EquivalentTo(expected));
        Assert.That(rules.MatchingMoves(seven, 0b00111), Is.Empty);
        Assert.That(rules.MatchingMoves(seven, 0), Is.EqualTo(new[] { new Move(seven, MoveKind.Trail) }));

        foreach (var move in expected)
        {
            Assert.That(rules.MatchingMoves(seven, move.Selection), Does.Contain(move));
        }
    }

    [Test]
    public void CaptureCandidatesIncludeGroupsOutsideTheSearchSubset()
    {
        var two = new Card(Suit.Hearts, 2);
        Card[] cards = [new(Suit.Clubs, 2), .. Card.Deck.Where(card => card.Rank >= 3).Take(14), new(Suit.Diamonds, 2), new(Suit.Spades, 2)];
        var rules = new MoveRules(cards.Select(TableEntry.Loose).ToArray(), [two], 0, false, requireCompleteCapture: true);
        var completeCapture = new Move(two, MoveKind.Capture, 1UL | (1UL << 15) | (1UL << 16));

        Assert.That(rules.CandidateMoves().Where(move => move.Kind is MoveKind.Capture), Is.EqualTo(new[] { completeCapture }));
        Assert.That(rules.MatchingMoves(two, completeCapture.Selection), Does.Contain(completeCapture));
    }

    [Test]
    public void DoubleSixCanBeCapturedAtItsPartValueOrItsTotal()
    {
        var six = new Card(Suit.Hearts, 6);
        var queen = new Card(Suit.Hearts, 12);
        var doubleSix = new TableEntry([new(Suit.Clubs, 6), new(Suit.Spades, 6)], 6, 2, 1, 1);
        var rules = new MoveRules([doubleSix, Loose(6, Suit.Diamonds), Loose(12)], [six, queen], 0, false);
        Move[] expected = [new(six, MoveKind.Capture, 0b011), new(queen, MoveKind.Capture, 0b101)];

        foreach (var move in expected)
        {
            Assert.That(rules.MatchingMoves(move.Card, move.Selection), Does.Contain(move));
            Assert.That(rules.CandidateMoves(), Does.Contain(move));
        }

        Assert.That(rules.MatchingMoves(queen, 0b011).Where(move => move.Kind == MoveKind.Capture), Is.Empty);
    }

    [Test]
    public void JackCanCaptureAnEightBuildWithALooseThree()
    {
        var jack = new Card(Suit.Clubs, 11);
        var king = new Card(Suit.Diamonds, 13);
        var build = new TableEntry([new(Suit.Diamonds, 7), new(Suit.Diamonds, 1)], 8, 1, 1, 1);
        var three = Loose(3, Suit.Spades);
        var rules = new MoveRules([Loose(6, Suit.Diamonds), three, build], [jack, king], 0, false);
        var capture = new Move(jack, MoveKind.Capture, 0b110);

        Assert.That(rules.MatchingMoves(jack, 0b110), Is.EqualTo(new[] { capture }));
        Assert.That(rules.CandidateMoves(), Does.Contain(capture));
        Assert.That(rules.MatchingMoves(jack, 0b100), Is.Empty);
        Assert.That(rules.MatchingMoves(jack, 0b111), Is.Empty);
        var doubleBuild = new MoveRules([three, build with { Parts = 2 }], [jack], 0, false);
        Assert.That(doubleBuild.MatchingMoves(jack, 0b11), Is.Empty);
        Assert.That(doubleBuild.CandidateMoves(), Does.Not.Contain(new Move(jack, MoveKind.Capture, 0b11)));
    }

    [Test]
    public void RaisingABuildRequiresTheSelectedCardsToMatchTheTarget()
    {
        var played = new Card(Suit.Hearts, 6);
        var cover = new Card(Suit.Diamonds, 13);
        var build = new TableEntry([new(Suit.Clubs, 2), new(Suit.Clubs, 5)], 7, 1, 1, 1);
        var rules = new MoveRules([build, Loose(13), Loose(2)], [played, cover], 0, false);

        Assert.That(rules.MatchingMoves(played, 0b011), Is.EqualTo(new[] { new Move(played, MoveKind.Build, 0b011, 13) }));
        Assert.That(rules.MatchingMoves(played, 0b101), Is.Empty);
        Assert.That(new MoveRules([build with { Parts = 2 }], [played, cover], 0, false).MatchingMoves(played, 1), Is.Empty);
    }

    [Test]
    public void SevenAndAnAceCanRaiseAFiveBuildAndJoinALooseKing()
    {
        var seven = new Card(Suit.Clubs, 7);
        var cover = new Card(Suit.Diamonds, 13);
        var five = new TableEntry([new(Suit.Clubs, 2), new(Suit.Clubs, 3)], 5, 1, 1, 1);
        TableEntry[] table = [Loose(13, Suit.Spades), Loose(1), five];
        var rules = new MoveRules(table, [seven, new(Suit.Diamonds, 7), new(Suit.Diamonds, 11), cover], 0, false);
        var raiseToDoubleKing = new Move(seven, MoveKind.Build, 0b111, 13);
        var raiseToKing = new Move(seven, MoveKind.Build, 0b110, 13);

        Assert.That(rules.MatchingMoves(seven, 0b111), Is.EqualTo(new[] { raiseToDoubleKing }));
        Assert.That(rules.MatchingMoves(seven, 0b110), Is.EqualTo(new[] { raiseToKing }));
        Assert.That(rules.MatchingMoves(seven, 0b101), Is.Empty);
        Assert.That(rules.CandidateMoves(), Does.Contain(raiseToDoubleKing).And.Contain(raiseToKing));
        Assert.That(new MoveRules(table, [seven], 0, false).MatchingMoves(seven, 0b111), Is.Empty);
    }

    [Test]
    public void CommitmentsPreventTrailingOrDiscardingTheOnlyCoverCard()
    {
        var played = new Card(Suit.Hearts, 8);
        var build = new TableEntry([new(Suit.Clubs, 3), new(Suit.Clubs, 5)], 8, 1, 0, 0);
        var rules = new MoveRules([build, Loose(8)], [played], 0, false);

        Assert.That(rules.MatchingMoves(played, 0), Is.Empty);
        Assert.That(rules.MatchingMoves(played, 2), Is.Empty);
        Assert.That(rules.MatchingMoves(played, 3).Single().Kind, Is.EqualTo(MoveKind.Capture));
        var spare = new Card(Suit.Diamonds, 4);
        var withSpare = new MoveRules([build], [played, spare], 0, false);
        Assert.That(withSpare.MatchingMoves(spare, 0), Is.EqualTo(new[] { new Move(spare, MoveKind.Trail) }));
        Assert.That(withSpare.CandidateMoves(), Does.Contain(new Move(spare, MoveKind.Trail)));
    }

    [Test]
    public void PartnerMayExtendWithoutCoverButCannotRaiseTheValueWithoutCover()
    {
        var played = new Card(Suit.Hearts, 6);
        var build = new TableEntry([new(Suit.Clubs, 3), new(Suit.Clubs, 5)], 8, 1, 2, 2);
        var rules = new MoveRules([build, Loose(2)], [played], 0, true);

        Assert.That(rules.MatchingMoves(played, 3).Single(), Is.EqualTo(new Move(played, MoveKind.Build, 3, 8)));
        Assert.That(rules.MatchingMoves(played, 1), Is.Empty);
    }

    [Test]
    public void SpecialCardsUseDifferentValuesForHandAndTable()
    {
        var ace = new Card(Suit.Hearts, 1);
        var played = new Card(Suit.Spades, 7);
        var rules = new MoveRules([Loose(1, Suit.Diamonds), Loose(8), Loose(6)], [ace, played, new(Suit.Hearts, 8)], 0, false);

        Assert.That(rules.MatchingMoves(ace, 6).Single().Kind, Is.EqualTo(MoveKind.Capture));
        Assert.That(rules.MatchingMoves(played, 1).Single(), Is.EqualTo(new Move(played, MoveKind.Build, 1, 8)));
        Assert.That(rules.MatchingMoves(ace, 1), Is.Empty);
    }

    [TestCase(Suit.Hearts, 1, 2, Suit.Clubs, 3, 3)]
    [TestCase(Suit.Spades, 2, 1, Suit.Clubs, 3, 3)]
    [TestCase(Suit.Diamonds, 10, 5, Suit.Spades, 2, 15)]
    public void SpecialCardsCanBePlayedInBuildsAtTheirLowerValues(Suit suit, int rank, int tableRank, Suit coverSuit, int coverRank, int target)
    {
        var played = new Card(suit, rank);
        var rules = new MoveRules([Loose(tableRank)], [played, new Card(coverSuit, coverRank)], 0, false);
        var build = new Move(played, MoveKind.Build, 1, target);

        Assert.That(rules.MatchingMoves(played, 1), Is.EqualTo(new[] { build }));
        Assert.That(rules.CandidateMoves(), Does.Contain(build));
    }

    [TestCase(14, Suit.Spades, 1)]
    [TestCase(15, Suit.Spades, 2)]
    [TestCase(16, Suit.Diamonds, 10)]
    public void AValueCardCanCoverARaisedDoubleBuild(int target, Suit coverSuit, int coverRank)
    {
        var played = new Card(Suit.Hearts, target - 13);
        var doubleBuild = new TableEntry([new(Suit.Clubs, 10), new(Suit.Clubs, 3), new(Suit.Diamonds, 13)], 13, 2, 1, 1);
        var rules = new MoveRules([doubleBuild, Loose(played.Rank), Loose(7), Loose(7, Suit.Diamonds)], [played, new Card(coverSuit, coverRank)], 0, false);
        var raised = new Move(played, MoveKind.Build, 0b0011, target);

        Assert.That(rules.MatchingMoves(played, raised.Selection), Does.Contain(raised));
        Assert.That(rules.CandidateMoves(), Does.Contain(raised));
        Assert.That(rules.MatchingMoves(played, 0b0001), Is.Empty);
        Assert.That(rules.MatchingMoves(played, 0b1101), Is.Empty);
    }

    [TestCase(14, Suit.Spades, 1)]
    [TestCase(15, Suit.Spades, 2)]
    [TestCase(16, Suit.Diamonds, 10)]
    public void OneValueCardCoversBothPartsOfADoubleBuild(int target, Suit coverSuit, int coverRank)
    {
        var played = new Card(Suit.Hearts, 7);
        var cover = new Card(coverSuit, coverRank);
        var tableRank = target - played.Rank;
        var existingBuild = new TableEntry([new(Suit.Spades, 7), new(Suit.Diamonds, tableRank)], target, 1, 1, 1);
        var rules = new MoveRules([Loose(tableRank), Loose(10), Loose(target - 10), existingBuild], [played, cover], 0, false);
        var build = new Move(played, MoveKind.Build, 0b0001, target);
        var fromLooseCards = new Move(played, MoveKind.Build, 0b0111, target);
        var extension = new Move(played, MoveKind.Build, 0b1001, target);

        Assert.That(rules.MatchingMoves(played, build.Selection), Does.Contain(build));
        Assert.That(rules.MatchingMoves(played, fromLooseCards.Selection), Does.Contain(fromLooseCards));
        Assert.That(rules.MatchingMoves(played, extension.Selection), Does.Contain(extension));
        Assert.That(rules.CandidateMoves(), Does.Contain(build).And.Contain(fromLooseCards).And.Contain(extension));

        var doubleBuild = new TableEntry([new(Suit.Clubs, tableRank), played, new(Suit.Clubs, 10), new(Suit.Clubs, target - 10)], target, 2, 0, 0);
        var captureRules = new MoveRules([doubleBuild], [cover], 0, false);

        Assert.That(captureRules.MatchingMoves(cover, 1), Is.EqualTo(new[] { new Move(cover, MoveKind.Capture, 1) }));
    }

    [Test]
    public void CardAndSpadeMajoritiesAwardOneAndTwoPoints()
    {
        IReadOnlyList<Card>[] piles = [[new(Suit.Clubs, 1), new(Suit.Hearts, 3), new(Suit.Diamonds, 10)], [new(Suit.Spades, 2), new(Suit.Spades, 3)]];
        var scores = Score.Calculate(piles, [1, 0]);

        Assert.That(scores.Select(score => score.CardMajority), Is.EqualTo(new[] { 1, 0 }));
        Assert.That(scores.Select(score => score.SpadeMajority), Is.EqualTo(new[] { 0, 2 }));
        Assert.That(scores.Select(score => (score.Aces, score.LittleTwoPoints, score.BigTenPoints, score.Total)), Is.EqualTo(new[] { (1, 0, 2, 5), (0, 1, 0, 3) }));
    }

    [Test]
    public void LargeBoardAcceptsASelectionOutsideTheComputerCandidateWindows()
    {
        var played = new Card(Suit.Hearts, 13);
        var table = Enumerable.Repeat(Loose(13), 30).ToArray();
        var rules = new MoveRules(table, [played], 0, false);
        var selection = (1UL << table.Length) - 1;

        Assert.That(rules.MatchingMoves(played, selection).Single().Kind, Is.EqualTo(MoveKind.Capture));
        Assert.That(rules.CandidateMoves().Count(), Is.LessThan(10_000));
    }

    [Test]
    public void EqualCardAndSpadeCountsGiveNoMajorityPoints()
    {
        IReadOnlyList<Card>[] piles = [[new(Suit.Spades, 2), new(Suit.Diamonds, 10)], [new(Suit.Spades, 1), new(Suit.Clubs, 1)]];
        var scores = Score.Calculate(piles, [1, 0]);

        Assert.That(scores.Select(score => score.Total), Is.EqualTo(new[] { 4, 2 }));
        Assert.That(scores.Select(score => score.CardMajority + score.SpadeMajority), Is.All.Zero);
    }

    private static TableEntry Loose(int rank, Suit suit = Suit.Clubs) => TableEntry.Loose(new Card(suit, rank));
}
