using Byggkasino.Strategies;

namespace Byggkasino.Training;

public sealed record TrainingResult(int Generation, StrategyParameters Parameters, Evaluation Evaluation);

public sealed class GeneticOptimizer(int players, int dealsPerSeat, int seed, bool requireCompleteCapture = false)
{
    private readonly Random random = new(seed);
    private readonly IPlayerStrategy opponent = new WeightedStrategy(PlayerStrategies.Tactical);
    private StrategyParameters champion = PlayerStrategies.OptimizedFor(players);
    private int generation;

    public StrategyParameters CurrentParameters => champion;

    public TrainingResult Step() => StepAsync().GetAwaiter().GetResult();

    public async Task<TrainingResult> StepAsync(Func<Task>? refresh = null)
    {
        generation++;
        var evaluationSeed = random.Next();
        var candidates = Enumerable.Range(0, 7).Select(_ => Mutate(champion)).Prepend(champion);
        var results = new List<TrainingResult>();

        foreach (var candidate in candidates)
        {
            var evaluation = await StrategyTournament.EvaluateAsync(new WeightedStrategy(candidate), opponent, players, dealsPerSeat, evaluationSeed, refresh, requireCompleteCapture);
            results.Add(new TrainingResult(generation, candidate, evaluation));
        }

        var best = results.OrderByDescending(result => result.Evaluation.WinRate)
            .ThenByDescending(result => result.Evaluation.AverageMargin)
            .First();
        champion = best.Parameters;

        return best;
    }

    private StrategyParameters Mutate(StrategyParameters parent)
    {
        var values = parent.Values().Select(value => Math.Clamp(value * (0.65 + random.NextDouble() * 0.7) + random.NextDouble() * 0.1 - 0.05, 0, 12)).ToArray();

        return StrategyParameters.FromValues(values);
    }
}
