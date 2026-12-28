using Byggkasino.Strategies;

namespace Byggkasino.Training;

public sealed record TrainingResult(int Generation, StrategyParameters Parameters, Evaluation Evaluation)
{
    internal (double WinRate, double Margin) Rank => (Evaluation.WinRate, Evaluation.AverageMargin);
}

public sealed class GeneticOptimizer(int players, int dealsPerSeat, int seed, StrategyParameters? start = null, TrainingFormat format = TrainingFormat.Deals)
{
    private readonly Random random = new(seed);
    private readonly IPlayerStrategy opponent = PlayerStrategies.Create(PlayerStrategies.Grandmaster, players, null);
    private StrategyParameters champion = start ?? PlayerStrategies.OptimizedFor(players);
    private int generation;

    public StrategyParameters CurrentParameters => champion;
    public TrainingResult? BestResult { get; private set; }

    public TrainingResult Step() => StepAsync().GetAwaiter().GetResult();

    public Task<Evaluation> ValidateAsync(Func<Task>? refresh = null) =>
        StrategyTournament.EvaluateAsync(new WeightedStrategy(BestResult?.Parameters ?? champion), opponent, players, dealsPerSeat * 2, seed ^ 0x5EED, format, refresh);

    public async Task<TrainingResult> StepAsync(Func<Task>? refresh = null)
    {
        generation++;
        var evaluationSeed = random.Next();
        var candidates = Enumerable.Range(0, 7).Select(_ => Mutate(champion)).Prepend(champion);
        var results = new List<TrainingResult>();

        foreach (var candidate in candidates)
        {
            var evaluation = await StrategyTournament.EvaluateAsync(new WeightedStrategy(candidate), opponent, players, dealsPerSeat, evaluationSeed, format, refresh);
            results.Add(new TrainingResult(generation, candidate, evaluation));
        }

        var best = results.MaxBy(result => result.Rank)!;
        champion = best.Parameters;

        if (BestResult is null || best.Rank.CompareTo(BestResult.Rank) > 0)
        {
            BestResult = best;
        }

        return best;
    }

    private StrategyParameters Mutate(StrategyParameters parent)
    {
        var values = parent.Values().Select(value => Math.Clamp(value * (0.65 + random.NextDouble() * 0.7) + random.NextDouble() * 0.1 - 0.05, 0, 12)).ToArray();

        return StrategyParameters.FromValues(values);
    }
}
