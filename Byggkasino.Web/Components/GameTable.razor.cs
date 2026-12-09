using System.Numerics;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Byggkasino.Strategies;
using Byggkasino.Training;

namespace Byggkasino.Web.Components;

public sealed partial class GameTable : IDisposable
{
    [Inject] private IJSRuntime JavaScript { get; set; } = null!;
    [Inject] private Random Random { get; set; } = null!;
    private readonly List<string> history = [];
    private readonly Dictionary<int, (TurnResult Result, string Action)> lastComputerMoves = [];
    private readonly string[] preferences = ["", "", "", ""];
    private readonly string[] names = ["", "", "", ""];
    private readonly string[] strategies = ["Optimerad", "Optimerad", "Optimerad", "Optimerad"];
    private IPlayerStrategy[] opponents = [];
    private CancellationTokenSource? computerTurns;
    private InteractiveGame? match;
    private UndoState? undoState;
    private StrategyParameters? customStrategy;
    private int playerCount = 2;
    private int humanCount = 1;
    private Card? handCard;
    private Card? draggedCard;
    private Move[] additionalDropMoves = [];
    private Move? computerPreview;
    private ulong selection;
    private bool firstTurnOfDeal;
    private bool resolvingComputerMove;
    private bool turbo;
    private bool sound = true;
    private bool showHistory;
    private bool confirmReset;

    private sealed record UndoState(InteractiveGame Match, int HistoryCount, KeyValuePair<int, (TurnResult Result, string Action)>[] ComputerMoves, bool FirstTurnOfDeal);

    private BrowserPreferences Browser => new(JavaScript);
    private int HumanCount => humanCount;
    private bool IsHumanTurn => match is not null && match.CurrentSeat < HumanCount;
    private bool CanChoose => match is { Deal.Finished: false } && IsHumanTurn;
    private string TableCaption => match switch
    {
        null => "REDO ATT SPELA",
        { Finished: true } => "SLUTRESULTAT",
        { Deal.Finished: true } => $"GIV {match.DealNumber} KLAR",
        _ => $"GIV {match.DealNumber} · OMGÅNG {match.Deal.Packet} / {match.Deal.PacketCount}"
    };

    private string ResultTitle => match!.Finished
        ? match.Winners.Count == 1 ? $"{Name(match.Winners[0])} vinner" : "Delad seger"
        : $"Resultat för giv {match.DealNumber}";

    private IEnumerable<Move> CardMoves => handCard is { } card ? match!.Deal.MoveCandidates.Where(move => move.Card == card) : [];
    private IEnumerable<Move> MatchingMoves => handCard is { } card ? match!.Deal.MatchingMoves(card, selection).OrderBy(move => move.Kind).ThenBy(move => move.BuildValue) : [];
    private bool CanTrail => CanChoose && handCard is { } card && match!.Deal.MatchingMoves(card, 0).Any();
    private Move? SuggestedCapture => Suggest(MoveKind.Capture);
    private Move? SuggestedBuild => Suggest(MoveKind.Build);
    private string SelectionHint => handCard is null ? "Välj ett kort från handen."
        : selection == 0 && CanTrail ? $"{handCard} valt. Välj bordskort eller lägg ut på den tomma kortplatsen."
        : additionalDropMoves.Length > 0 ? $"{handCard} valt. Välj ett drag eller markera fler bordskort."
        : MatchingMoves.Any() ? $"{handCard} valt. Välj hur du vill spela kortet."
        : CardMoves.Any() ? $"{handCard} valt. Markera kort eller byggen på bordet."
        : $"{handCard} kan inte spelas nu. Välj ett annat kort för att behålla täckningen för ditt bygge.";

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender is false)
        {
            return;
        }

        turbo = await Browser.GetAsync("turbo") == "true";
        sound = await Browser.GetAsync("sound") is not "false";
        for (var seat = 0; seat < preferences.Length; seat++)
        {
            preferences[seat] = await Browser.GetAsync($"name-{seat}") ?? "";
        }

        if (await Browser.GetAsync("trained") is { } saved)
        {
            try
            {
                customStrategy = StrategyFile.Read(saved);
            }
            catch (Exception exception) when (exception is JsonException or FormatException)
            {
                customStrategy = null;
            }
        }

        StateHasChanged();
    }

    private string DefaultName(int seat) => seat < HumanCount ? "Du" : $"Dator {seat + 1 - HumanCount}";
    private string Name(int seat) => match is null ? string.IsNullOrWhiteSpace(preferences[seat]) ? DefaultName(seat) : preferences[seat].Trim() : names[seat];
    private string Avatar(int seat) => Name(seat)[..1].ToUpperInvariant();

    private string SideDetail(int side)
    {
        if (match is null)
        {
            return side < HumanCount ? "Människa" : strategies[side];
        }

        var seats = DealSeats(side).ToArray();
        var cards = seats.SelectMany(match.Deal.Captured).ToArray();

        return seats.Length == 0 ? "Utslagen" : $"{cards.Length} kort · {cards.Count(card => card.Suit == Suit.Spades)} spader · {cards.Count(card => card.Rank == 1)} ess";
    }

    private IEnumerable<int> DealSeats(int side) => match is { } game
        ? Enumerable.Range(0, game.Deal.PlayerCount).Where(seat => game.Seat(seat) == side)
        : [];

    private IEnumerable<Card> SideSweepCards(int side) => DealSeats(side).SelectMany(seat => match!.Deal.SweepCards(seat));
    private IEnumerable<Card> SideValueCards(int side) => DealSeats(side).SelectMany(seat => match!.Deal.Captured(seat))
        .Where(card => card.Points > 0).OrderBy(card => card.HandValue).ThenBy(card => card.Suit);

    private void ChangeHumanCount(ChangeEventArgs args) => humanCount = args.Value is "0" ? 0 : 1;

    private async Task StartAsync()
    {
        for (var seat = 0; seat < playerCount; seat++)
        {
            names[seat] = Name(seat);
        }

        match = new InteractiveGame(playerCount, false, Random) { PointTarget = 16 };
        history.Clear();
        PrepareDeal();

        for (var seat = 0; seat < playerCount; seat++)
        {
            await Browser.SaveAsync($"name-{seat}", preferences[seat]);
        }

        await StartDealTurnsAsync();
    }

    private async Task NextDealAsync()
    {
        match!.NextDeal();
        PrepareDeal();
        await StartDealTurnsAsync();
    }

    private async Task StartDealTurnsAsync()
    {
        if (sound)
        {
            await Browser.ShuffleAsync();
        }

        await ComputerTurnsAsync();
    }

    private void PrepareDeal()
    {
        undoState = null;
        firstTurnOfDeal = true;
        lastComputerMoves.Clear();
        opponents = strategies.Take(playerCount).Select(name => PlayerStrategies.Create(name, match!.Deal.PlayerCount, customStrategy)).ToArray();
        history.Insert(0, $"Giv {match!.DealNumber}. {names[match.Seat(match.Deal.Dealer)]} delar ut.");
    }

    private void ChooseCard(Card card)
    {
        additionalDropMoves = [];
        handCard = handCard == card ? null : card;
    }

    private void ToggleEntry(int index) => SelectEntries(selection ^ (1UL << index));
    private void ClearSelection() => SelectEntries(0);

    private void SelectEntries(ulong entries)
    {
        additionalDropMoves = [];
        selection = entries;
    }

    private void StartDrag(Card card)
    {
        SelectEntries(handCard is { } previous && previous != card ? 0 : selection);
        handCard = card;
        draggedCard = card;
    }

    private void EndDrag() => draggedCard = null;

    private Task DropOnEntryAsync(int index)
    {
        if (CanChoose is false || draggedCard is not { } card)
        {
            return Task.CompletedTask;
        }

        handCard = card;
        selection |= 1UL << index;
        EndDrag();
        var deal = match!.Deal;
        var moves = deal.MatchingMoves(card, selection).Take(2).ToArray();
        additionalDropMoves = Enumerable.Range(0, deal.Table.Count)
            .Select(slot => 1UL << slot)
            .Where(slot => (selection & slot) == 0)
            .SelectMany(slot => deal.MatchingMoves(card, selection | slot))
            .OrderBy(move => move.Kind)
            .ThenBy(move => move.BuildValue)
            .ToArray();

        var largerMoves = CardMoves.Where(move => move.Selection != selection && (move.Selection & selection) == selection);

        if (moves is [{ Kind: MoveKind.Capture }] && deal.Hand(deal.CurrentPlayer).Count == 1)
        {
            var alternatives = additionalDropMoves.Concat(largerMoves).ToArray();

            if (alternatives.All(move => move.Kind == MoveKind.Capture))
            {
                var combinedSelection = alternatives.Aggregate(selection, (combined, move) => combined | move.Selection);
                var capture = new Move(card, MoveKind.Capture, combinedSelection);

                if (deal.MatchingMoves(card, combinedSelection).Contains(capture))
                {
                    return PlayHumanAsync(capture);
                }
            }
        }

        var hasLargerMove = additionalDropMoves.Length > 0 || largerMoves.Any();

        return moves.Length == 1 && hasLargerMove is false ? PlayHumanAsync(moves[0]) : Task.CompletedTask;
    }

    private Task TrailAsync() => CanTrail && handCard is { } card
        ? TrailCardAsync(card)
        : Task.CompletedTask;

    private Task TrailCardAsync(Card card) => PlayHumanAsync(new Move(card, MoveKind.Trail));

    private Task DropOnEmptySlotAsync()
    {
        if (draggedCard is not { } card)
        {
            return Task.CompletedTask;
        }

        handCard = card;
        EndDrag();

        return TrailAsync();
    }

    private Move? Suggest(MoveKind kind) => CardMoves.Where(move => move.Kind == kind)
        .OrderByDescending(move => BitOperations.PopCount(move.Selection & selection))
        .ThenByDescending(move => BitOperations.PopCount(move.Selection))
        .Select(move => (Move?)move)
        .FirstOrDefault();

    private string MoveLabel(Move move) => move.Kind == MoveKind.Capture ? "Ta in" : $"Bygg till {BuildDescription(move)}";

    private string AddedCards(Move move) => string.Join(" ", MoveRules.SelectedIndices(move.Selection & ~selection)
        .Select(index => match!.Deal.Table[index])
        .Select(entry => entry.IsBuild ? $"bygget på {entry.Value}" : entry.Cards[0].ToString()));

    private string BuildDescription(Move move)
    {
        var build = match!.Deal.PreviewBuild(move);

        return build.Parts == 1 ? $"{build.Value}" : $"{build.Parts} × {build.Value}";
    }

    private async Task PlayHumanAsync(Move move)
    {
        if (CanChoose is false || match!.Deal.MatchingMoves(move.Card, move.Selection).Contains(move) is false)
        {
            return;
        }

        var playedMatch = match!;
        undoState = new UndoState(playedMatch.Copy(), history.Count, lastComputerMoves.ToArray(), firstTurnOfDeal);
        await PlayAsync(move);

        if (match == playedMatch)
        {
            await ComputerTurnsAsync();
        }
    }

    private void UndoMove()
    {
        if (undoState is not { } previous)
        {
            return;
        }

        Dispose();
        match = previous.Match;
        history.RemoveRange(0, history.Count - previous.HistoryCount);
        lastComputerMoves.Clear();

        foreach (var (seat, move) in previous.ComputerMoves)
        {
            lastComputerMoves.Add(seat, move);
        }

        firstTurnOfDeal = previous.FirstTurnOfDeal;
        undoState = null;
        computerPreview = null;
        resolvingComputerMove = false;
        handCard = null;
        draggedCard = null;
        ClearSelection();
    }

    private async Task PlayAsync(Move move)
    {
        var buildDescription = move.Kind == MoveKind.Build ? BuildDescription(move) : "";
        var result = match!.Play(move);
        var action = move.Kind switch
        {
            MoveKind.Trail => $"lade ut {move.Card}",
            MoveKind.Capture => $"tog in {string.Join(" ", result.Cards.Where(card => card != move.Card))} med {move.Card}",
            _ => $"byggde till {buildDescription} med {string.Join(" ", result.Cards)}"
        };
        var sweepDescription = result.SweepCancelled ? " Tabbe! En tidigare tabbe kvittades." : result.Sweep ? " Tabbe!" : "";
        var description = $"{names[result.Player]} {action}.{sweepDescription}";
        history.Insert(0, description);

        if (result.Player >= HumanCount)
        {
            var moveLabel = move.Kind switch
            {
                MoveKind.Capture => "Tog in",
                MoveKind.Build => $"Byggde till {buildDescription}",
                _ => "Lade ut"
            };
            lastComputerMoves[result.Player] = (result, moveLabel);
        }

        if (result.RemainingCardsRecipient is int recipient)
        {
            history.Insert(0, $"{names[recipient]} fick bordets återstående kort: {string.Join(" ", result.RemainingCards)}.");
        }

        firstTurnOfDeal = false;
        handCard = null;
        draggedCard = null;
        ClearSelection();

        if (sound)
        {
            await (result.Sweep ? Browser.PlaySweepAsync() : Browser.PlayAsync(move.Kind == MoveKind.Capture));
        }
    }

    private async Task ComputerTurnsAsync()
    {
        if (computerTurns is not null)
        {
            return;
        }

        using var source = new CancellationTokenSource();
        computerTurns = source;

        try
        {
            while (source.IsCancellationRequested is false && match is { Deal.Finished: false } && IsHumanTurn is false)
            {
                StateHasChanged();
                await Task.Delay(firstTurnOfDeal || turbo is false ? 300 : 20, source.Token);
                var move = match.Deal.ChooseMove(opponents[match.CurrentSeat], Random);
                computerPreview = move;
                StateHasChanged();
                var fastPreview = turbo && firstTurnOfDeal is false;
                var previewDuration = firstTurnOfDeal ? 1400 : fastPreview ? 250 : 850;

                if (move.Kind == MoveKind.Trail)
                {
                    await Task.Delay(previewDuration, source.Token);
                }
                else
                {
                    var transitionDuration = fastPreview ? 110 : 210;
                    await Task.Delay(previewDuration - transitionDuration, source.Token);
                    resolvingComputerMove = true;
                    StateHasChanged();
                    await Task.Delay(transitionDuration, source.Token);
                }

                computerPreview = null;
                resolvingComputerMove = false;
                await PlayAsync(move);
            }
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
        }
        finally
        {
            if (computerTurns == source)
            {
                computerTurns = null;
            }
        }
    }

    private async Task ToggleTurboAsync()
    {
        turbo = !turbo;
        await Browser.SaveAsync("turbo", turbo ? "true" : "false");
    }

    private async Task ToggleSoundAsync()
    {
        sound = !sound;
        if (sound)
        {
            await Browser.PlayAsync();
        }

        await Browser.SaveAsync("sound", sound ? "true" : "false");
    }

    private void Reset()
    {
        Dispose();
        match = null;
        undoState = null;
        handCard = null;
        draggedCard = null;
        computerPreview = null;
        resolvingComputerMove = false;
        lastComputerMoves.Clear();
        ClearSelection();
        confirmReset = false;
        showHistory = false;
    }

    public void Dispose()
    {
        computerTurns?.Cancel();
        computerTurns = null;
    }
}
