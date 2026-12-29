using Byggkasino.Strategies;
using Byggkasino.Training;
using NUnit.Framework;

namespace Byggkasino.Tests;

public sealed class GameTests
{
    [Test]
    public void OpeningDrawRedrawsOnlyThePlayersTiedForHighest()
    {
        var draw = OpeningDraw.Draw(4, new Random(1));

        Assert.That(draw.Rounds, Has.Count.EqualTo(2));
        Assert.That(draw.Rounds[0].Select(card => card.Seat), Is.EqualTo([0, 1, 2, 3]));
        Assert.That(draw.Rounds[1].Select(card => card.Seat), Is.EqualTo([0, 2]));
        Assert.That(draw.Rounds.SelectMany(round => round).Select(card => card.Card), Is.Unique);
        Assert.That(draw.Dealer, Is.EqualTo(0));
    }

    [Test]
    public void KingTakesAllCardsFromTheOpponentsDoubleFourAndLooseFive()
    {
        var ace = new Card(Suit.Hearts, 1);
        var king = new Card(Suit.Clubs, 13);
        var three = new Card(Suit.Diamonds, 3);
        var four = new Card(Suit.Diamonds, 4);
        var five = new Card(Suit.Diamonds, 5);
        Card[] opening =
        [
            ace, new(Suit.Clubs, 4), king, new(Suit.Clubs, 6), three, four,
            new(Suit.Hearts, 2), new(Suit.Hearts, 3), new(Suit.Hearts, 7), new(Suit.Hearts, 8), five, new(Suit.Diamonds, 11)
        ];
        var game = new Game(2, 1, new OpeningDeckRandom(opening));
        game.Play(new Move(ace, MoveKind.Build, 0b0011, 4));
        var capture = new Move(king, MoveKind.Capture, 0b0101);

        var result = game.Play(capture);

        Assert.That(result.Cards, Is.EquivalentTo(new[] { ace, three, four, five, king }));
        Assert.That(game.Table.SelectMany(entry => entry.Cards), Is.EqualTo(new[] { new Card(Suit.Diamonds, 11) }));
    }

    [Test]
    public void FourPlayersEachLoseOneSweepWhenTheLastPlayerSweeps()
    {
        var firstQueen = new Card(Suit.Hearts, 12);
        var secondSweep = new Card(Suit.Diamonds, 5);
        Card[] opening =
        [
            firstQueen, secondSweep, new(Suit.Clubs, 3), new(Suit.Clubs, 4), new(Suit.Diamonds, 3), new(Suit.Diamonds, 7),
            new(Suit.Clubs, 5), new(Suit.Hearts, 11), new(Suit.Clubs, 2), new(Suit.Diamonds, 4),
            new(Suit.Clubs, 8), new(Suit.Clubs, 9), new(Suit.Diamonds, 8), new(Suit.Diamonds, 9), new(Suit.Hearts, 9), new(Suit.Spades, 9),
            new(Suit.Clubs, 10), new(Suit.Hearts, 10), new(Suit.Clubs, 6), new(Suit.Clubs, 12)
        ];
        var game = new Game(4, 3, new OpeningDeckRandom(opening));
        game.Play(new Move(firstQueen, MoveKind.Capture, 0b1111));
        game.Play(new Move(new Card(Suit.Clubs, 3), MoveKind.Trail));
        var otherSweep = game.Play(new Move(new Card(Suit.Diamonds, 3), MoveKind.Capture, 1));

        Assert.That(otherSweep.SweepCancelled, Is.False);
        Assert.That(Enumerable.Range(0, 4).Select(game.Sweeps), Is.EqualTo(new[] { 1, 0, 1, 0 }));

        game.Play(new Move(new Card(Suit.Clubs, 5), MoveKind.Trail));
        game.Play(new Move(secondSweep, MoveKind.Capture, 1));
        game.Play(new Move(new Card(Suit.Clubs, 4), MoveKind.Trail));
        game.Play(new Move(new Card(Suit.Diamonds, 7), MoveKind.Trail));
        game.Play(new Move(new Card(Suit.Hearts, 11), MoveKind.Capture, 0b11));

        Assert.That(Enumerable.Range(0, 4).Select(game.Sweeps), Is.EqualTo(new[] { 2, 0, 1, 1 }));

        game.Play(new Move(new Card(Suit.Clubs, 8), MoveKind.Trail));
        var finalSweep = game.Play(new Move(new Card(Suit.Diamonds, 8), MoveKind.Capture, 1));

        Assert.That(finalSweep.SweepCancelled, Is.True);
        Assert.That(Enumerable.Range(0, 4).Select(game.Sweeps), Is.EqualTo(new[] { 1, 0, 0, 0 }));
        Assert.That(game.SweepCards(0), Is.EqualTo(new[] { firstQueen }));
    }

    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void EveryCardIsAccountedForWhenAGameFinishes(int players)
    {
        var strategy = new RandomTestMoves();

        for (var seed = 0; seed < 100; seed++)
        {
            var random = new Random(seed);
            var game = new Game(players, seed % players, random);
            Assert.That(game.Table, Has.Count.EqualTo(4));

            var turns = 0;
            var sweeps = new int[players];
            int? lastCapture = null;
            TurnResult? turn = null;
            while (game.Finished is false)
            {
                var move = game.ChooseMove(strategy, random);
                turn = game.Play(move);

                if (move.Kind == MoveKind.Capture)
                {
                    lastCapture = turn.Player;

                    if (turn.Sweep)
                    {
                        sweeps[turn.Player]++;
                        var cancelsSweep = sweeps.All(count => count > 0);
                        Assert.That(turn.SweepCancelled, Is.EqualTo(cancelsSweep));
                        Assert.That(game.SweepCards(turn.Player).Contains(move.Card), Is.EqualTo(cancelsSweep is false));

                        if (cancelsSweep)
                        {
                            for (var player = 0; player < players; player++)
                            {
                                sweeps[player]--;
                            }
                        }

                        Assert.That(Enumerable.Range(0, players).Select(game.Sweeps), Is.EqualTo(sweeps));
                    }
                }

                turns++;
            }

            if (turn!.RemainingCards.Count > 0)
            {
                Assert.That(turn.RemainingCardsRecipient, Is.EqualTo(lastCapture ?? game.Dealer));
                Assert.That(game.Captured(turn.RemainingCardsRecipient!.Value), Is.SupersetOf(turn.RemainingCards));
            }

            var cards = Enumerable.Range(0, players).SelectMany(game.Captured).ToArray();
            Assert.That(turns, Is.EqualTo(48));
            Assert.That(game.Packet, Is.EqualTo(12 / players));
            Assert.That(cards, Is.EquivalentTo(Card.Deck));
            var scores = game.Scores!;
            Assert.That(scores, Has.Count.EqualTo(players));
            var majorityPoints = scores.Sum(score => score.CardMajority + score.SpadeMajority);
            Assert.That(scores.Sum(score => score.SpecialCards), Is.EqualTo(7));
            Assert.That(scores.Sum(score => score.Total), Is.EqualTo(7 + majorityPoints + sweeps.Sum()));
        }
    }

    [Test]
    public void TiedCardMajoritiesAccumulateUntilASideWinsTheBonus()
    {
        var random = new Random(234);
        var match = new InteractiveGame(2, false, random) { PointTarget = 100 };
        var strategy = new RandomTestMoves();

        for (var bonus = 1; bonus <= 3; bonus++)
        {
            Assert.That(match.Deal.CardMajorityPoints, Is.EqualTo(bonus));
            var totalsBeforeDeal = match.Totals.ToArray();

            while (match.Deal.Finished is false)
            {
                match.Play(match.Deal.ChooseMove(strategy, random));
            }

            var scores = match.Deal.Scores!;

            if (bonus < 3)
            {
                Assert.That(scores.Select(score => score.Cards), Is.EqualTo([26, 26]));
                Assert.That(scores.Select(score => score.CardMajority), Is.All.Zero);
                Assert.That(match.NextCardMajorityPoints, Is.EqualTo(bonus + 1));
            }
            else
            {
                var winner = scores[0].Cards > scores[1].Cards ? 0 : 1;
                var score = scores[winner];
                var otherPoints = score.SpadeMajority + score.SpecialCards + score.Sweeps;
                Assert.That(score.CardMajority, Is.EqualTo(3));
                Assert.That(scores[1 - winner].CardMajority, Is.Zero);
                Assert.That(match.Totals[winner] - totalsBeforeDeal[winner], Is.EqualTo(otherPoints + 3));
                Assert.That(match.NextCardMajorityPoints, Is.EqualTo(1));
            }

            match.NextDeal();
        }

        Assert.That(match.Deal.CardMajorityPoints, Is.EqualTo(1));
    }

    [Test]
    public void FirstToSixteenUsesPointsForThreePlayers()
    {
        var random = new Random(715);
        var match = new InteractiveGame(3, false, random) { PointTarget = 16 };
        var strategy = new RandomTestMoves();

        while (match.Finished is false && match.DealNumber < 20)
        {
            while (match.Deal.Finished is false)
            {
                match.Play(match.Deal.ChooseMove(strategy, random));
            }

            var highScore = match.Totals.Max();
            Assert.That(match.Finished, Is.EqualTo(highScore >= 16 && match.Totals.Count(score => score == highScore) == 1));

            if (match.Finished is false)
            {
                match.NextDeal();
                Assert.That(match.Deal.PlayerCount, Is.EqualTo(3));
            }
        }

        Assert.That(match.Winners, Has.Count.EqualTo(1));
    }

    [Test]
    public void MatchCopyCanReplayTheSameDealIndependentlyThroughScoring()
    {
        var random = new Random(8);
        var match = new InteractiveGame(2, true, random);
        var strategy = new RandomTestMoves();

        for (var turn = 0; turn < 7; turn++)
        {
            match.Play(match.Deal.ChooseMove(strategy, random));
        }

        var checkpoint = match.Copy();
        var board = match.Deal.Table.ToArray();
        var next = match.CurrentSeat;
        var hand = match.Deal.Hand(match.Deal.CurrentPlayer).ToArray();
        var moves = new List<Move>();

        while (match.Deal.Finished is false)
        {
            var move = match.Deal.ChooseMove(strategy, random);
            moves.Add(move);
            match.Play(move);
        }

        Assert.That(checkpoint.Finished, Is.False);
        Assert.That(checkpoint.CurrentSeat, Is.EqualTo(next));
        Assert.That(checkpoint.Deal.Table, Is.EqualTo(board));
        Assert.That(checkpoint.Deal.Hand(checkpoint.Deal.CurrentPlayer), Is.EqualTo(hand));
        Assert.That(checkpoint.Totals, Is.All.Zero);

        foreach (var move in moves)
        {
            checkpoint.Play(move);
        }

        Assert.That(checkpoint.Deal.Scores, Is.EqualTo(match.Deal.Scores));
        Assert.That(checkpoint.Totals, Is.EqualTo(match.Totals));
        Assert.That(checkpoint.Winners, Is.EqualTo(match.Winners));

        for (var player = 0; player < match.Deal.PlayerCount; player++)
        {
            Assert.That(checkpoint.Deal.Captured(player), Is.EqualTo(match.Deal.Captured(player)));
            Assert.That(checkpoint.Deal.SweepCards(player), Is.EqualTo(match.Deal.SweepCards(player)));
        }
    }

    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void InteractiveMatchRotatesDealerAndReturnsGlobalSeat(int players)
    {
        var random = new Random(715);
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(players));
        var match = new InteractiveGame(players, false, random);
        var dealer = match.Seat(match.Deal.Dealer);
        while (match.Deal.Finished is false)
        {
            var seat = match.CurrentSeat;
            Assert.That(match.Play(match.Deal.ChooseMove(strategy, random)).Player, Is.EqualTo(seat));
        }

        Assert.That(match.Totals.Sum(), Is.EqualTo(match.Deal.Scores!.Sum(score => score.Total)));
        match.NextDeal();
        Assert.That(match.Seat(match.Deal.Dealer), Is.EqualTo((dealer + 1) % players));
        Assert.That(match.DealNumber, Is.EqualTo(2));

        while (match.Finished is false && match.DealNumber < 20)
        {
            while (match.Deal.Finished is false)
            {
                match.Play(match.Deal.ChooseMove(strategy, random));
            }

            if (match.Finished is false)
            {
                match.NextDeal();
            }
        }

        Assert.That(match.Winners, Has.Count.EqualTo(1));
    }

    [Test]
    public void ComputerCandidatesAgreeWithDirectValidationOnSmallBoards()
    {
        var random = new Random(5407);
        var game = new Game(4, 0, random);

        while (game.Finished is false)
        {
            if (game.Table.Count <= 8)
            {
                var manual = Enumerable.Range(0, 1 << game.Table.Count).SelectMany(selection =>
                    game.Hand(game.CurrentPlayer).SelectMany(card => game.MatchingMoves(card, (ulong)selection)));
                Assert.That(game.MoveCandidates, Is.EquivalentTo(manual));
            }

            game.Play(game.ChooseMove(new RandomTestMoves(), random));
        }
    }

    [Test]
    public void ARevealedCoverIsRememberedUntilTheOwnerPlaysIt()
    {
        var five = new Card(Suit.Hearts, 5);
        var cover = new Card(Suit.Diamonds, 11);
        var otherJack = new Card(Suit.Clubs, 11);
        var four = new Card(Suit.Clubs, 4);
        Card[] opening =
        [
            five, cover, otherJack, new(Suit.Clubs, 7), new(Suit.Spades, 2), new(Suit.Hearts, 8),
            new(Suit.Clubs, 6), new(Suit.Diamonds, 12), new(Suit.Diamonds, 5), new(Suit.Diamonds, 3),
            new(Suit.Hearts, 7), new(Suit.Clubs, 9), new(Suit.Diamonds, 8), four,
            new(Suit.Hearts, 13), new(Suit.Spades, 9)
        ];
        var game = new Game(3, 2, new OpeningDeckRandom(opening));
        var random = new Random(0);
        game.Play(new Move(five, MoveKind.Build, 1, 11));
        game.Play(game.MoveCandidates.Single(move => move.Card == otherJack && move.Kind is MoveKind.Capture));
        Assert.That(game.Table.Any(entry => entry.IsBuild), Is.False);

        var trail = game.ChooseMove(new InspectingStrategy(context =>
        {
            Assert.That(context.KnownCoverValues[0], Is.EqualTo(1 << 11));
            Assert.That(context.UnseenCards, Does.Contain(cover));

            return new Move(four, MoveKind.Trail);
        }), random);
        game.Play(trail);
        game.Play(new Move(cover, MoveKind.Trail));
        game.ChooseMove(new InspectingStrategy(context =>
        {
            Assert.That(context.KnownCoverValues[0], Is.Zero);
            Assert.That(context.UnseenCards, Does.Not.Contain(cover));

            return context.LegalMoves[0];
        }), random);
    }

    [TestCase(7, 8)]
    [TestCase(8, 7)]
    public void HandReadingChangesItsMoveWhenTheOpponentCanSweep(int opposingRank, int safeRank)
    {
        var queen = new Card(Suit.Clubs, 12);
        Card[] opening =
        [
            queen, new(Suit.Diamonds, opposingRank), new(Suit.Clubs, 7), new(Suit.Clubs, 8),
            new(Suit.Clubs, 2), new(Suit.Clubs, 3), new(Suit.Diamonds, 9), new(Suit.Clubs, 13),
            new(Suit.Hearts, 7), new(Suit.Hearts, 8), new(Suit.Diamonds, 3), new(Suit.Clubs, 4)
        ];
        var game = new Game(2, 1, new OpeningDeckRandom(opening));
        game.Play(new Move(queen, MoveKind.Capture, 0b1111));
        var strategy = PlayerStrategies.CreateHandReading(2);

        var move = game.ChooseMove(strategy, new Random(0));

        Assert.That(move.Kind, Is.EqualTo(MoveKind.Trail));
        Assert.That(move.Card.Rank, Is.EqualTo(safeRank));
    }

    [Test]
    public void CheaterTrailsToForceAWinningEndgameInsteadOfTakingTheImmediateCapture()
    {
        var handReading = PlayerStrategies.CreateHandReading(2);
        var cheater = PlayerStrategies.Create(PlayerStrategies.Cheater, 2, null);
        var game = CreateEndgame();
        var player = game.CurrentPlayer;
        var random = new Random(0);

        var move = game.ChooseMove(cheater, random);

        Assert.That(game.ChooseMove(handReading, random).Kind, Is.EqualTo(MoveKind.Capture));
        Assert.That(move, Is.EqualTo(new Move(new Card(Suit.Clubs, 10), MoveKind.Trail)));
        game.Play(move);

        foreach (var reply in game.MoveCandidates)
        {
            var line = CreateEndgame();
            line.Play(move);
            line.Play(reply);

            while (line.Finished is false)
            {
                line.Play(line.ChooseMove(cheater, random));
            }

            var scores = line.Scores!;
            Assert.That(scores[player].Total - scores[1 - player].Total, Is.GreaterThanOrEqualTo(2));
        }

        Game CreateEndgame()
        {
            var position = new Game(2, 1, new Random(11));

            while (position.Hand(0).Count + position.Hand(1).Count > 4 || position.RemainingDeck > 0)
            {
                position.Play(position.ChooseMove(handReading, new Random(0)));
            }

            return position;
        }
    }

    [Test]
    public void StrategyTrainingIsReproducibleAndJsonRoundTrips()
    {
        var first = new GeneticOptimizer(2, 4, 202).Step();
        var second = new GeneticOptimizer(2, 4, 202).Step();

        Assert.That(first, Is.EqualTo(second));
        Assert.That(StrategyFile.Read(StrategyFile.Write(first.Parameters)), Is.EqualTo(first.Parameters));
        Assert.That(() => StrategyFile.Read("{}"), Throws.TypeOf<System.Text.Json.JsonException>());
    }

    [Test]
    public async Task StrategyTrainingAndValidationUseGrandmasterOnSeparateDeals()
    {
        const int seed = 202;
        const int dealsPerSeat = 16;
        var optimizer = new GeneticOptimizer(2, dealsPerSeat, seed);
        var trained = optimizer.Step();
        var candidate = new WeightedStrategy(trained.Parameters);
        var grandmaster = PlayerStrategies.Create(PlayerStrategies.Grandmaster, 2, null);
        var trainingSeed = new Random(seed).Next();

        var validated = await optimizer.ValidateAsync();

        Assert.That(trained.Evaluation, Is.EqualTo(StrategyTournament.Evaluate(candidate, grandmaster, 2, dealsPerSeat, trainingSeed)));
        Assert.That(validated, Is.EqualTo(StrategyTournament.Evaluate(candidate, grandmaster, 2, dealsPerSeat * 2, seed ^ 0x5EED)));
        Assert.That(optimizer.CurrentParameters, Is.EqualTo(trained.Parameters));
    }

    [Test]
    public async Task MatchEvaluationPlaysToSixteenAndBalancesTheSeats()
    {
        var strategy = PlayerStrategies.Create(PlayerStrategies.Grandmaster, 2, null);

        var result = await StrategyTournament.EvaluateAsync(strategy, strategy, 2, 8, 42, TrainingFormat.Matches);

        Assert.That(result.Games, Is.EqualTo(16));
        Assert.That(result.Wins, Is.EqualTo(8));
        Assert.That(result.Ties, Is.Zero);
        Assert.That(result.AveragePoints, Is.GreaterThanOrEqualTo(8));
    }

    [Test]
    public async Task DealTournamentSplitsEachTiedWinBetweenTheLeaders()
    {
        var participants = Enumerable.Range(1, 3)
            .Select(player => ($"Strategi {player}", (IPlayerStrategy)new RandomTestMoves())).ToArray();

        var standings = await StrategyTournament.RunTournamentAsync(participants, 100, 615, TrainingFormat.Deals, (_, _) => Task.CompletedTask);

        Assert.That(standings.Select(standing => standing.Matches), Is.All.EqualTo(100));
        Assert.That(standings.Sum(standing => standing.Ties), Is.GreaterThan(0));
        Assert.That(standings.Sum(standing => standing.SplitWins), Is.EqualTo(100 - standings.Sum(standing => standing.Wins)).Within(1e-10));
        Assert.That(standings.Sum(standing => standing.WinShare), Is.EqualTo(1).Within(1e-10));
    }

    [Test]
    public async Task FourStrategiesSimulateIndividualMatchesToSixteen()
    {
        var participants = Enumerable.Range(1, 4)
            .Select(player => ($"Strategi {player}", (IPlayerStrategy)new RandomTestMoves())).ToArray();
        var reportedMatches = 0;
        var first = await StrategyTournament.RunMatchesAsync(participants, 1, 615, (count, _) =>
        {
            reportedMatches = count;

            return Task.CompletedTask;
        });
        var repeated = await StrategyTournament.RunMatchesAsync(participants, 1, 615, (_, _) => Task.CompletedTask);

        Assert.That(reportedMatches, Is.EqualTo(1));
        Assert.That(first, Is.EqualTo(repeated));
        Assert.That(first.Select(standing => standing.Wins), Is.EqualTo([1, 0, 0, 0]));
        Assert.That(first[0].AveragePoints, Is.GreaterThanOrEqualTo(16));
    }

    private sealed class InspectingStrategy(Func<StrategyContext, Move> choose) : IPlayerStrategy
    {
        public Move ChooseMove(StrategyContext context, Random random) => choose(context);
    }

    private sealed class RandomTestMoves : IPlayerStrategy
    {
        public Move ChooseMove(StrategyContext context, Random random) => context.LegalMoves[random.Next(context.LegalMoves.Count)];
    }
}

internal sealed class OpeningDeckRandom(Card[] opening) : Random(0)
{
    private readonly Card[] cards = Card.Deck.ToArray();

    public override int Next(int minValue, int maxValue)
    {
        if (maxValue != cards.Length || minValue >= opening.Length)
        {
            return base.Next(minValue, maxValue);
        }

        var index = Array.IndexOf(cards, opening[minValue], minValue);
        (cards[minValue], cards[index]) = (cards[index], cards[minValue]);

        return index;
    }
}
