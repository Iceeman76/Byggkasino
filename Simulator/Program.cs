using System.Diagnostics;
using Byggkasino.Strategies;
using Byggkasino.Training;

var requireCompleteCapture = args.Contains("--complete-capture", StringComparer.Ordinal);
args = args.Where(argument => argument is not "--complete-capture").ToArray();

if (args.Length == 0 || args[0] is not ("compare" or "train" or "benchmark"))
{
    Console.WriteLine("Usage: Simulator compare|train|benchmark [players=2] [deals-per-side=24] [seed=42] [generations=12] [strategy.json] [--complete-capture]");
    return args.Length == 0 ? 0 : 1;
}

var players = args.Length > 1 ? Parse(1, 2, 4) : 2;
var deals = args.Length > 2 ? Parse(2, 1, 100000) : 24;
var seed = args.Length > 3 ? Parse(3, 0, int.MaxValue) : 42;
var generations = args.Length > 4 ? Parse(4, 1, 10000) : 12;
var path = args.Length > 5 ? args[5] : "evolved-strategy.json";
var stopwatch = Stopwatch.StartNew();

if (requireCompleteCapture)
{
    Console.WriteLine("Complete captures required.");
}

if (args[0] == "train")
{
    var optimizer = new GeneticOptimizer(players, deals, seed, requireCompleteCapture);
    var result = optimizer.Step();
    Print($"Generation {result.Generation}", result.Evaluation);

    for (var generation = 1; generation < generations; generation++)
    {
        result = optimizer.Step();
        Print($"Generation {result.Generation}", result.Evaluation);
    }

    File.WriteAllText(path, StrategyFile.Write(result.Parameters));
    Console.WriteLine($"Saved {Path.GetFullPath(path)}");
    Print("Validation", StrategyTournament.Evaluate(new WeightedStrategy(result.Parameters), new WeightedStrategy(PlayerStrategies.Tactical), players, deals * 2, seed ^ 0x5EED, requireCompleteCapture));
}
else
{
    var candidate = args.Length > 5 ? StrategyFile.Read(File.ReadAllText(path)) : PlayerStrategies.OptimizedFor(players);
    Print("Optimized vs tactical", StrategyTournament.Evaluate(new WeightedStrategy(candidate), new WeightedStrategy(PlayerStrategies.Tactical), players, deals, seed, requireCompleteCapture));

    if (args[0] == "compare")
    {
        Print("Optimized vs greedy", StrategyTournament.Evaluate(new WeightedStrategy(candidate), new WeightedStrategy(PlayerStrategies.Greedy), players, deals, seed, requireCompleteCapture));
        Print("Optimized vs random", StrategyTournament.Evaluate(new WeightedStrategy(candidate), new RandomStrategy(), players, deals, seed, requireCompleteCapture));
    }
}

Console.WriteLine($"Elapsed {stopwatch.Elapsed.TotalSeconds:F2}s");
return 0;

int Parse(int index, int minimum, int maximum) => int.TryParse(args[index], out var value) && value >= minimum && value <= maximum
    ? value
    : throw new ArgumentException($"Argument {index} must be between {minimum} and {maximum}.");

static void Print(string label, Evaluation result) =>
    Console.WriteLine($"{label,-22} {result.Wins,5} wins / {result.Ties,4} ties / {result.Deals,5} deals · {result.WinRate,7:P1} · {result.AveragePoints:F2} points · {result.AverageMargin:+0.00;-0.00;0.00} margin");
