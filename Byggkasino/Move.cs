namespace Byggkasino;

public enum MoveKind { Trail, Capture, Build }

public readonly record struct Move(Card Card, MoveKind Kind, ulong Selection = 0, int BuildValue = 0);

public sealed record TableEntry(IReadOnlyList<Card> Cards, int Value, int Parts = 0, int Owner = -1, int LastBuilder = -1)
{
    public bool IsBuild => Parts > 0;
    internal int TotalValue => IsBuild ? Value * Parts : Value;
    internal int CaptureValues => BuildCaptureValues(Value, TotalValue);
    internal bool CanBeCapturedWith(int handValue) => (CaptureValues & (1 << handValue)) is not 0;

    internal static int BuildCaptureValues(int value, int totalValue) => (1 << value) | (totalValue <= 16 ? 1 << totalValue : 0);

    public static TableEntry Loose(Card card) => new(Array.AsReadOnly(new[] { card }), card.Rank);
}

public sealed record TurnResult(int Player, Move Move, IReadOnlyList<Card> Cards, bool Sweep)
{
    public bool SweepCancelled { get; init; }
    public int? RemainingCardsRecipient { get; init; }
    public IReadOnlyList<Card> RemainingCards { get; init; } = [];
}
