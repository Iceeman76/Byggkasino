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
    public void CaptureRequiresDisjointGroupsAndMatchingBuild()
    {
        var played = new Card(Suit.Hearts, 7);
        var build = new TableEntry([new(Suit.Clubs, 2), new(Suit.Clubs, 5)], 7, 1, 1, 1);
        var rules = new MoveRules([Loose(7), Loose(3), Loose(4), Loose(4, Suit.Diamonds), build], [played], 0, false);

        Move[] expected = [new(played, MoveKind.Capture, 0b10111), new(played, MoveKind.Capture, 0b11011)];

        Assert.That(rules.CandidateMoves().Where(move => move.Kind is MoveKind.Capture), Is.EquivalentTo(expected));
        Assert.That(rules.MatchingMoves(played, 0b00111), Is.Empty);
        Assert.That(rules.MatchingMoves(played, 0b10110), Is.Empty);
        Assert.That(rules.MatchingMoves(played, 0b11111), Is.Empty);
        Assert.That(rules.MatchingMoves(new Card(Suit.Spades, 7), 0b10111), Is.Empty);
        Assert.That(rules.MatchingMoves(played, 0), Is.Empty);

        foreach (var move in expected)
        {
            Assert.That(rules.MatchingMoves(played, move.Selection), Does.Contain(move));
        }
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
    public void KingCanCaptureADoubleFourAndALooseFive()
    {
        var king = new Card(Suit.Clubs, 13);
        var doubleFour = new TableEntry([new(Suit.Clubs, 4), new(Suit.Hearts, 4)], 4, 2, 1, 1);
        var rules = new MoveRules([doubleFour, Loose(5)], [king], 0, false);
        var capture = new Move(king, MoveKind.Capture, 0b11);
        var partialBuild = new MoveRules([doubleFour, Loose(9)], [king], 0, false);

        Assert.That(rules.MatchingMoves(king, capture.Selection), Is.EqualTo(new[] { capture }));
        Assert.That(rules.CandidateMoves(), Is.EqualTo(new[] { capture }));
        Assert.That(rules.MatchingMoves(king, 0b01), Is.Empty);
        Assert.That(partialBuild.MatchingMoves(king, 0b11), Is.Empty);
        Assert.That(partialBuild.CandidateMoves(), Is.EqualTo(new[] { new Move(king, MoveKind.Trail) }));
    }

    [Test]
    public void RaisingADoubleFourNeedsOneTwoForEachPart()
    {
        var played = new Card(Suit.Hearts, 2);
        var doubleFour = new TableEntry([new(Suit.Clubs, 4), new(Suit.Hearts, 4)], 4, 2, 1, 1);
        Card[] hand = [played, new(Suit.Hearts, 6), new(Suit.Clubs, 10)];
        var withoutLooseTwo = new MoveRules([doubleFour], hand, 0, false);
        var withLooseTwo = new MoveRules([doubleFour, Loose(2)], hand, 0, false);
        var raise = new Move(played, MoveKind.Build, 0b11, 6);

        Assert.That(withoutLooseTwo.MatchingMoves(played, 0b01), Is.Empty);
        Assert.That(withoutLooseTwo.CandidateMoves().Where(move => move.Card == played && move.Kind is MoveKind.Build), Is.Empty);
        Assert.That(withLooseTwo.MatchingMoves(played, 0b01), Is.Empty);
        Assert.That(withLooseTwo.MatchingMoves(played, 0b11), Is.EqualTo(new[] { raise }));
        Assert.That(withLooseTwo.CandidateMoves().Where(move => move.Card == played && move.Kind is MoveKind.Build), Is.EqualTo(new[] { raise }));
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
        var rules = new MoveRules([build, Loose(2)], [played, cover], 0, false);

        Assert.That(rules.MatchingMoves(played, 1), Is.EqualTo(new[] { new Move(played, MoveKind.Build, 1, 13) }));
        Assert.That(rules.MatchingMoves(played, 0b11), Is.Empty);
        Assert.That(new MoveRules([build with { Parts = 2 }], [played, cover], 0, false).MatchingMoves(played, 1), Is.Empty);
    }

    [Test]
    public void SevenAndAnAceCanRaiseAFiveBuildWhenNoCaptureExists()
    {
        var seven = new Card(Suit.Clubs, 7);
        var cover = new Card(Suit.Diamonds, 13);
        var five = new TableEntry([new(Suit.Clubs, 2), new(Suit.Clubs, 3)], 5, 1, 1, 1);
        TableEntry[] table = [Loose(1), five];
        var rules = new MoveRules(table, [seven, cover], 0, false);
        var raiseToKing = new Move(seven, MoveKind.Build, 0b11, 13);

        Assert.That(rules.MatchingMoves(seven, 0b11), Is.EqualTo(new[] { raiseToKing }));
        Assert.That(rules.MatchingMoves(seven, 0b10), Is.Empty);
        Assert.That(rules.CandidateMoves(), Does.Contain(raiseToKing));
        Assert.That(new MoveRules(table, [seven], 0, false).MatchingMoves(seven, 0b11), Is.Empty);
    }

    [Test]
    public void StoranCanCoverARaisedTenAndASeparateGroupWithThePlayedCard()
    {
        var three = new Card(Suit.Spades, 3);
        var storan = new Card(Suit.Diamonds, 10);
        var ten = new TableEntry([new(Suit.Clubs, 8), new(Suit.Hearts, 2)], 10, 1, 1, 1);
        TableEntry[] table = [Loose(12, Suit.Hearts), Loose(12, Suit.Diamonds), Loose(6, Suit.Hearts), Loose(11, Suit.Diamonds), ten, Loose(13, Suit.Hearts)];
        Card[] hand = [three, new(Suit.Spades, 9), new(Suit.Spades, 11), storan];
        var rules = new MoveRules(table, hand, 0, false);
        var build = new Move(three, MoveKind.Build, 0b110100, 16);

        Assert.That(rules.MatchingMoves(three, build.Selection), Is.EqualTo(new[] { build }));
        Assert.That(rules.CandidateMoves(), Does.Contain(build));
        Assert.That(rules.MatchingMoves(three, 0b010100), Is.Empty);
        Assert.That(new MoveRules(table, [three], 0, false).MatchingMoves(three, build.Selection), Is.Empty);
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
        Assert.That(withSpare.CandidateMoves(), Is.EquivalentTo(new[] { new Move(played, MoveKind.Capture, 1), new Move(spare, MoveKind.Trail) }));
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
        var buildRules = new MoveRules([Loose(1, Suit.Diamonds)], [played, new(Suit.Hearts, 8)], 0, false);
        Assert.That(buildRules.MatchingMoves(played, 1).Single(), Is.EqualTo(new Move(played, MoveKind.Build, 1, 8)));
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

    [Test]
    public void AnAceCanCoverARaisedDoubleBuild()
    {
        var played = new Card(Suit.Diamonds, 1);
        var matchingCard = new Card(Suit.Hearts, 1);
        var doubleBuild = new TableEntry([new(Suit.Clubs, 10), new(Suit.Clubs, 3), new(Suit.Diamonds, 13)], 13, 2, 1, 1);
        var rules = new MoveRules([doubleBuild, TableEntry.Loose(matchingCard), Loose(8), Loose(9)], [played, new Card(Suit.Spades, 1)], 0, false);
        var raised = new Move(played, MoveKind.Build, 0b0011, 14);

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
    public void CaptureMustIncludeGroupsOutsideTheComputerCandidateWindows()
    {
        var played = new Card(Suit.Hearts, 13);
        var spare = new Card(Suit.Clubs, 2);
        var table = Enumerable.Repeat(Loose(13), 30).ToArray();
        var rules = new MoveRules(table, [played, spare], 0, false);
        var selection = (1UL << table.Length) - 1;

        var capture = new Move(played, MoveKind.Capture, selection);

        Assert.That(rules.MatchingMoves(played, selection), Is.EqualTo(new[] { capture }));
        Assert.That(rules.MatchingMoves(played, 1), Is.Empty);
        var trail = new Move(spare, MoveKind.Trail);
        Assert.That(rules.MatchingMoves(spare, 0), Is.EqualTo(new[] { trail }));
        Assert.That(rules.CandidateMoves(), Is.EquivalentTo(new[] { capture, trail }));
    }

    [Test]
    public void CaptureOutsideBothCandidateWindowsStillBlocksLayingOutThatCard()
    {
        var king = new Card(Suit.Hearts, 13);
        var five = new Card(Suit.Spades, 5);
        TableEntry[] table = [.. Enumerable.Repeat(Loose(12), 13), Loose(7), Loose(6), .. Enumerable.Repeat(Loose(12), 15)];
        var rules = new MoveRules(table, [king, five], 0, false);

        Assert.That(rules.MatchingMoves(king, 0), Is.Empty);
        Assert.That(rules.CandidateMoves(), Is.EquivalentTo(new[] { new Move(king, MoveKind.Capture, (1UL << 13) | (1UL << 14)), new Move(five, MoveKind.Trail) }));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void FiveCanBeLaidOutWhileAceCanTakeABuild(int owner)
    {
        var five = new Card(Suit.Spades, 5);
        var ace = new Card(Suit.Spades, 1);
        var build = new TableEntry([new(Suit.Hearts, 6), new(Suit.Diamonds, 8)], 14, 1, owner, owner);
        var rules = new MoveRules([Loose(10), build, Loose(11)], [five, ace], 0, false);
        var trail = new Move(five, MoveKind.Trail);

        Assert.That(rules.MatchingMoves(five, 0), Is.EqualTo(new[] { trail }));
        Assert.That(rules.MatchingMoves(ace, 0), Is.Empty);
        Assert.That(rules.CandidateMoves(), Is.EquivalentTo(new[] { trail, new Move(ace, MoveKind.Capture, 0b010) }));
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
