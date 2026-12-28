using System.Diagnostics;
using Byggkasino.Strategies;
using Byggkasino.Training;

if (args.Length == 0 || args[0] is not ("compare" or "train" or "benchmark" or "cheater"))
{
    Console.WriteLine("Usage: Simulator compare|train|benchmark|cheater [players=2] [deals-per-side=24] [seed=42] [generations=12] [strategy.json]");
    return args.Length == 0 ? 0 : 1;
}

var players = args.Length > 1 ? Parse(1, 2, 4) : 2;
var deals = args.Length > 2 ? Parse(2, 1, 100000) : 24;
var seed = args.Length > 3 ? Parse(3, 0, int.MaxValue) : 42;
var generations = args.Length > 4 ? Parse(4, 1, 10000) : 12;
var path = args.Length > 5 ? args[5] : "evolved-strategy.json";
var stopwatch = Stopwatch.StartNew();

if (args[0] == "train")
{
    var optimizer = new GeneticOptimizer(players, deals, seed);
    var result = optimizer.Step();
    Print($"Generation {result.Generation}", result.Evaluation);

    for (var generation = 1; generation < generations; generation++)
    {
        result = optimizer.Step();
        Print($"Generation {result.Generation}", result.Evaluation);
    }

    var best = optimizer.BestResult!;
    File.WriteAllText(path, StrategyFile.Write(best.Parameters));
    Console.WriteLine($"Saved generation {best.Generation} to {Path.GetFullPath(path)}");
    Print($"Validation vs {PlayerStrategies.Grandmaster}", await optimizer.ValidateAsync());
}
else if (args[0] == "cheater")
{
    var candidate = PlayerStrategies.Create(PlayerStrategies.Cheater, players, null);
    var handReading = PlayerStrategies.CreateHandReading(players);
    Print($"{PlayerStrategies.Cheater} vs tidigare Fuskare", StrategyTournament.Evaluate(candidate, handReading, players, deals, seed));

    foreach (var name in PlayerStrategies.BuiltInNames.Where(name => name is not PlayerStrategies.Cheater))
    {
        var opponent = PlayerStrategies.Create(name, players, null);
        Print($"{PlayerStrategies.Cheater} vs {name}", StrategyTournament.Evaluate(candidate, opponent, players, deals, seed));
    }
}
else
{
    var candidate = args.Length > 5 ? StrategyFile.Read(File.ReadAllText(path)) : PlayerStrategies.OptimizedFor(players);
    Print($"{PlayerStrategies.Grandmaster} vs {PlayerStrategies.Master}", StrategyTournament.Evaluate(new WeightedStrategy(candidate), new WeightedStrategy(PlayerStrategies.Tactical), players, deals, seed));

    if (args[0] == "compare")
    {
        Print($"{PlayerStrategies.Grandmaster} vs {PlayerStrategies.Beginner}", StrategyTournament.Evaluate(new WeightedStrategy(candidate), new WeightedStrategy(PlayerStrategies.Greedy), players, deals, seed));
    }
}

Console.WriteLine($"Elapsed {stopwatch.Elapsed.TotalSeconds:F2}s");
return 0;

int Parse(int index, int minimum, int maximum) => int.TryParse(args[index], out var value) && value >= minimum && value <= maximum
    ? value
    : throw new ArgumentException($"Argument {index} must be between {minimum} and {maximum}.");

static void Print(string label, Evaluation result) =>
    Console.WriteLine($"{label,-30} {result.Wins,5} wins / {result.Ties,4} ties / {result.Deals,5} deals · {result.WinRate,7:P1} · {result.AveragePoints:F2} points · {result.AverageMargin:+0.00;-0.00;0.00} margin");
