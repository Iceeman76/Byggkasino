using System.Runtime.CompilerServices;

namespace Byggkasino.Web.Components;

[InterpolatedStringHandler]
public sealed class CardText(int literalLength, int formattedCount)
{
    private readonly List<object> parts = new(formattedCount + (literalLength > 0 ? 1 : 0));

    internal IReadOnlyList<object> Parts => parts;

    public void AppendLiteral(string text) => parts.Add(text);

    public void AppendFormatted(object? value)
    {
        switch (value)
        {
            case Card card:
                parts.Add(card);
                break;
            case CardText text:
                parts.AddRange(text.parts);
                break;
            case IEnumerable<Card> cards:
                AppendList(cards);
                break;
            case IEnumerable<CardText> messages:
                AppendList(messages);
                break;
            default:
                AppendLiteral(value?.ToString() ?? "");
                break;
        }
    }

    private void AppendList<T>(IEnumerable<T> items)
    {
        var separator = "";

        foreach (var item in items)
        {
            AppendLiteral(separator);
            AppendFormatted(item);
            separator = " ";
        }
    }

    public static implicit operator CardText(string text) => new(text.Length, 0) { parts = { text } };

    public override string ToString() => string.Concat(parts);
}
