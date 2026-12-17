using Byggkasino.Strategies;
using System.Diagnostics;

namespace Byggkasino.Training;

public sealed record Evaluation(int Wins, int Ties, int Deals, double AveragePoints, double AverageMargin)
{
    public double WinRate => (Wins + Ties * 0.5) / Deals;
}

public sealed record MatchStanding(string Name, int Matches, int Wins, double AveragePoints)
{
    public double WinShare => (double)Wins / Matches;
}

public static class StrategyTournament
{
    public static async Task<IReadOnlyList<MatchStanding>> RunMatchesAsync(IReadOnlyList<(string Name, IPlayerStrategy Strategy)> participants, int matches, int seed, Func<int, IReadOnlyList<MatchStanding>, Task> report, bool requireCompleteCapture = false)
    {
        var players = participants.Count;
        var wins = new int[players];
        var points = new int[players];
        var seats = Enumerable.Range(0, players).ToArray();
        var seeds = new Random(seed);
        var refresh = Stopwatch.StartNew();
        IReadOnlyList<MatchStanding> standings = [];

        for (var completed = 1; completed <= matches; completed++)
        {
            var random = new Random(seeds.Next());
            random.Shuffle(seats);
            var match = new InteractiveGame(players, false, random, requireCompleteCapture) { PointTarget = 16 };

            while (match.Finished is false)
            {
                var strategy = participants[seats[match.CurrentSeat]].Strategy;
                match.Play(match.Deal.ChooseMove(strategy, random));

                if (match.Deal.Finished && match.Finished is false)
                {
                    match.NextDeal();
                }
            }

            var winner = match.Winners.Single();
            wins[seats[winner]]++;

            for (var seat = 0; seat < players; seat++)
            {
                var participant = seats[seat];
                points[participant] += match.Totals[seat];
            }

            if (completed == matches || refresh.ElapsedMilliseconds >= 80)
            {
                standings = participants.Select((participant, index) => new MatchStanding(participant.Name, completed, wins[index], (double)points[index] / completed))
                    .OrderByDescending(standing => standing.WinShare)
                    .ThenByDescending(standing => standing.AveragePoints)
                    .ToArray();
                await report(completed, standings);
                refresh.Restart();
            }
        }

        return standings;
    }

    public static Evaluation Evaluate(IPlayerStrategy candidate, IPlayerStrategy opponent, int players, int dealsPerSeat, int seed, bool requireCompleteCapture = false) =>
        EvaluateAsync(candidate, opponent, players, dealsPerSeat, seed, requireCompleteCapture: requireCompleteCapture).GetAwaiter().GetResult();

    public static async Task<Evaluation> EvaluateAsync(IPlayerStrategy candidate, IPlayerStrategy opponent, int players, int dealsPerSeat, int seed, Func<Task>? refresh = null, bool requireCompleteCapture = false)
    {
        var wins = 0;
        var ties = 0;
        var points = 0;
        var margin = 0;
        var seeds = new Random(seed);

        for (var deal = 0; deal < dealsPerSeat; deal++)
        {
            var dealSeed = seeds.Next();
            for (var candidateSide = 0; candidateSide < players; candidateSide++)
            {
                var random = new Random(dealSeed);
                var game = new Game(players, random.Next(players), random, requireCompleteCapture);

                while (game.Finished is false)
                {
                    var strategy = game.CurrentPlayer == candidateSide ? candidate : opponent;
                    game.Play(game.ChooseMove(strategy, random));
                }

                var scores = game.Scores!;
                var ownPoints = scores[candidateSide].Total;
                var opposingPoints = scores.Where((_, side) => side != candidateSide).Max(score => score.Total);
                points += ownPoints;
                margin += ownPoints - opposingPoints;
                wins += ownPoints > opposingPoints ? 1 : 0;
                ties += ownPoints == opposingPoints ? 1 : 0;
            }

            if (refresh is not null && (deal + 1) % 4 == 0)
            {
                await refresh();
            }
        }

        var deals = players * dealsPerSeat;

        return new Evaluation(wins, ties, deals, (double)points / deals, (double)margin / deals);
    }
}
