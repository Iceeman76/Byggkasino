using Byggkasino.Strategies;
using System.Diagnostics;

namespace Byggkasino.Training;

public enum TrainingFormat { Deals, Matches }

public sealed record Evaluation(int Wins, int Ties, int Deals, double AveragePoints, double AverageMargin)
{
    public int Games => Deals;
    public double WinRate => (Wins + Ties * 0.5) / Deals;
}

public sealed record MatchStanding(string Name, int Matches, int Wins, double AveragePoints)
{
    public int Ties { get; init; }
    public double SplitWins { get; init; }
    public double WinShare => (Wins + SplitWins) / Matches;
}

public static class StrategyTournament
{
    public static Task<IReadOnlyList<MatchStanding>> RunMatchesAsync(IReadOnlyList<(string Name, IPlayerStrategy Strategy)> participants, int matches, int seed, Func<int, IReadOnlyList<MatchStanding>, Task> report) =>
        RunTournamentAsync(participants, matches, seed, TrainingFormat.Matches, report);

    public static async Task<IReadOnlyList<MatchStanding>> RunTournamentAsync(IReadOnlyList<(string Name, IPlayerStrategy Strategy)> participants, int games, int seed, TrainingFormat format, Func<int, IReadOnlyList<MatchStanding>, Task> report)
    {
        var players = participants.Count;
        var wins = new int[players];
        var ties = new int[players];
        var splitWins = new double[players];
        var points = new int[players];
        var seats = Enumerable.Range(0, players).ToArray();
        var seeds = new Random(seed);
        var refresh = Stopwatch.StartNew();
        IReadOnlyList<MatchStanding> standings = [];

        for (var completed = 1; completed <= games; completed++)
        {
            var random = new Random(seeds.Next());
            random.Shuffle(seats);
            var match = new InteractiveGame(players, format is TrainingFormat.Deals, random) { PointTarget = 16 };
            PlayMatch(match, seats.Select(participant => participants[participant].Strategy).ToArray(), random);

            if (match.Winners is [var winner])
            {
                wins[seats[winner]]++;
            }
            else
            {
                var share = 1.0 / match.Winners.Count;

                foreach (var leader in match.Winners)
                {
                    ties[seats[leader]]++;
                    splitWins[seats[leader]] += share;
                }
            }

            for (var seat = 0; seat < players; seat++)
            {
                var participant = seats[seat];
                points[participant] += match.Totals[seat];
            }

            if (completed == games || refresh.ElapsedMilliseconds >= 80)
            {
                standings = participants.Select((participant, index) => new MatchStanding(participant.Name, completed, wins[index], (double)points[index] / completed) { Ties = ties[index], SplitWins = splitWins[index] })
                    .OrderByDescending(standing => standing.WinShare)
                    .ThenByDescending(standing => standing.AveragePoints)
                    .ToArray();
                await report(completed, standings);
                refresh.Restart();
            }
        }

        return standings;
    }

    public static Evaluation Evaluate(IPlayerStrategy candidate, IPlayerStrategy opponent, int players, int dealsPerSeat, int seed) =>
        EvaluateAsync(candidate, opponent, players, dealsPerSeat, seed).GetAwaiter().GetResult();

    public static Task<Evaluation> EvaluateAsync(IPlayerStrategy candidate, IPlayerStrategy opponent, int players, int dealsPerSeat, int seed, Func<Task>? refresh = null) =>
        EvaluateAsync(candidate, opponent, players, dealsPerSeat, seed, TrainingFormat.Deals, refresh);

    public static async Task<Evaluation> EvaluateAsync(IPlayerStrategy candidate, IPlayerStrategy opponent, int players, int gamesPerSeat, int seed, TrainingFormat format, Func<Task>? refresh = null)
    {
        var wins = 0;
        var ties = 0;
        var points = 0;
        var margin = 0;
        var seeds = new Random(seed);

        for (var sample = 0; sample < gamesPerSeat; sample++)
        {
            var sampleSeed = seeds.Next();
            for (var candidateSide = 0; candidateSide < players; candidateSide++)
            {
                var scores = format is TrainingFormat.Matches
                    ? EvaluateMatch(candidate, opponent, players, candidateSide, sampleSeed)
                    : EvaluateDeal(candidate, opponent, players, candidateSide, sampleSeed);
                var ownPoints = scores[candidateSide];
                var opposingPoints = scores.Where((_, side) => side != candidateSide).Max();
                points += ownPoints;
                margin += ownPoints - opposingPoints;
                wins += ownPoints > opposingPoints ? 1 : 0;
                ties += ownPoints == opposingPoints ? 1 : 0;
            }

            if (refresh is not null && (sample + 1) % 4 == 0)
            {
                await refresh();
            }
        }

        var games = players * gamesPerSeat;

        return new Evaluation(wins, ties, games, (double)points / games, (double)margin / games);
    }

    private static IReadOnlyList<int> EvaluateDeal(IPlayerStrategy candidate, IPlayerStrategy opponent, int players, int candidateSide, int seed)
    {
        var random = new Random(seed);
        var game = new Game(players, random.Next(players), random);

        while (game.Finished is false)
        {
            var strategy = game.CurrentPlayer == candidateSide ? candidate : opponent;
            game.Play(game.ChooseMove(strategy, random));
        }

        return game.Scores!.Select(score => score.Total).ToArray();
    }

    private static IReadOnlyList<int> EvaluateMatch(IPlayerStrategy candidate, IPlayerStrategy opponent, int players, int candidateSide, int seed)
    {
        var strategies = new IPlayerStrategy[players];
        Array.Fill(strategies, opponent);
        strategies[candidateSide] = candidate;
        var match = new InteractiveGame(players, false, new Random(seed)) { PointTarget = 16 };
        PlayMatch(match, strategies, new Random(seed));

        return match.Totals;
    }

    private static void PlayMatch(InteractiveGame match, IReadOnlyList<IPlayerStrategy> strategies, Random random)
    {
        while (match.Finished is false)
        {
            var strategy = strategies[match.CurrentSeat];
            match.Play(match.Deal.ChooseMove(strategy, random));

            if (match.Deal.Finished && match.Finished is false)
            {
                match.NextDeal();
            }
        }
    }
}
