using System.Numerics;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Byggkasino.Strategies;
using Byggkasino.Training;

namespace Byggkasino.Web.Components;

public sealed partial class GameTable : IDisposable
{
    private static readonly string[] ComputerNames = ["Ben", "Mary", "Joe", "Alex"];
    private static readonly string[] DefaultComputerAvatars = ["gambler", "woman", "sheriff", "robot"];
    private static readonly (string Key, string Label)[] AvatarOptions =
    [
        ("fox", "Räv"), ("bear", "Björn"), ("squirrel", "Ekorre"),
        ("badger", "Grävling"), ("rabbit", "Kanin"), ("raccoon", "Tvättbjörn"),
        ("wolf", "Varg"), ("otter", "Utter"), ("lynx", "Lodjur"),
        ("girl", "Flicka"), ("woman", "Kvinna"), ("boy", "Pojke"), ("man", "Man"),
        ("professor", "Galen professor"), ("robot", "Robot"), ("gambler", "Gambler"), ("sheriff", "Sheriff"),
        ("snowman", "Snögubbe"), ("santa", "Tomte")
    ];

    [Inject] private IJSRuntime JavaScript { get; set; } = null!;
    [Inject] private Random Random { get; set; } = null!;
    [Inject] private Func<int, OpeningDraw> DrawOpeningCards { get; set; } = null!;
    private readonly List<CardText> history = [];
    private readonly List<TableEntry?> boardSlots = [];
    private readonly Dictionary<TableEntry, BoardPosition> placedEntries = [];
    private readonly Dictionary<int, ComputerMove> lastComputerMoves = [];
    private readonly string[] preferences = ["", "", "", ""];
    private readonly string[] avatarChoices = ["", "", "", ""];
    private readonly string[] names = ["", "", "", ""];
    private readonly string[] strategies = [PlayerStrategies.Grandmaster, PlayerStrategies.Grandmaster, PlayerStrategies.Grandmaster, PlayerStrategies.Grandmaster];
    private IPlayerStrategy[] opponents = [];
    private CancellationTokenSource? computerTurns;
    private DotNetObjectReference<GameTable>? boardDropReference;
    private TaskCompletionSource? dealRender;
    private ElementReference activeTable;
    private InteractiveGame? match;
    private OpeningDraw? openingDraw;
    private UndoState? undoState;
    private StrategyParameters? customStrategy;
    private int playerCount = 2;
    private int humanCount = 1;
    private Card? handCard;
    private Move? moveHint;
    private Move[] offeredMoves = [];
    private Move? computerPreview;
    private ulong selection;
    private bool firstTurnOfDeal;
    private bool resolvingComputerMove;
    private GameSpeed speed = GameSpeed.Normal;
    private GameSpeed computerPreviewSpeed = GameSpeed.Normal;
    private PlayMode playMode = PlayMode.Competition;
    private CoachFeedback? coachFeedback;
    private CardText? coachObservation;
    private bool sound = true;
    private bool showHistory;
    private bool confirmReset;

    private sealed record BoardPosition(int X, int Y);
    private sealed record ComputerMove(TurnResult Result, string Action, int Packet, TableEntry[] BuildsBeforeMove);
    private sealed record UndoState(InteractiveGame Match, int HistoryCount, KeyValuePair<int, ComputerMove>[] ComputerMoves, bool FirstTurnOfDeal, TableEntry?[] BoardSlots, KeyValuePair<TableEntry, BoardPosition>[] PlacedEntries, CoachFeedback? CoachFeedback, CardText? CoachObservation);

    private BrowserPreferences Browser => new(JavaScript);
    private int HumanCount => humanCount;
    private bool IsHumanTurn => match is not null && match.CurrentSeat < HumanCount;
    private bool CanChoose => dealRender is null && match is { Deal.Finished: false } && IsHumanTurn;
    private bool ShowHints => playMode is not PlayMode.Competition;
    private bool AllowsUndo => playMode is not PlayMode.Competition;
    private string TableCaption => match switch
    {
        null => openingDraw is null ? "REDO ATT SPELA" : "HUGG OM GIVEN",
        { Finished: true } => "SLUTRESULTAT",
        { Deal.Finished: true } => $"GIV {match.DealNumber} KLAR",
        _ => $"GIV {match.DealNumber} · OMGÅNG {match.Deal.Packet} / {match.Deal.PacketCount}"
    };

    private string ResultTitle => match!.Finished
        ? match.Winners.Count == 1 ? $"{Name(match.Winners[0])} vinner" : "Delad seger"
        : $"Resultat för giv {match.DealNumber}";

    private IEnumerable<Move> CardMoves => handCard is { } card ? match!.Deal.MoveCandidates.Where(move => move.Card == card) : [];
    private IEnumerable<Move> MatchingMoves => handCard is { } card ? match!.Deal.MatchingMoves(card, selection).OrderBy(move => move.Kind).ThenBy(move => move.BuildValue) : [];
    private IEnumerable<Move> CaptureExtensions => CardMoves.Where(move => move.Kind is MoveKind.Capture && move.Selection != selection && (move.Selection & selection) == selection);
    private IEnumerable<Move> AdditionalMoves => offeredMoves.Length > 0 ? offeredMoves
        : ShowHints && selection is not 0 && handCard is { } card ? MovesAddingOneEntry(card).Where(move => move.Kind is MoveKind.Capture).Concat(CaptureExtensions).Distinct()
        : [];
    private bool CanTrail => handCard is { } card && CanLayOut(card);
    private bool CanLayOut(Card card) => CanChoose && match!.Deal.MatchingMoves(card, 0).Any();
    private Move? SuggestedCapture => ShowHints ? Suggest(MoveKind.Capture) : null;
    private Move? SuggestedBuild => ShowHints ? Suggest(MoveKind.Build) : null;
    private CardText SelectionHint => handCard is { } card ? (CardText)$"{card} {SelectionInstruction}" : "Välj ett kort från handen.";
    private string SelectionInstruction => selection == 0 && CanTrail ? "valt. Välj bordskort."
        : offeredMoves.Length > 0 ? "valt. Välj ett drag eller markera fler bordskort."
        : selection == 0 && SuggestedCapture is not null ? "kan ta in. Markera bordskort för att ta in eller bygga."
        : MatchingMoves.Any() ? "valt. Välj hur du vill spela kortet."
        : selection is not 0 && SuggestedCapture is { } capture && (capture.Selection & selection) == selection
            ? "valt. Välj en fångst som tar med alla grupper, eller markera fler bordskort."
        : CardMoves.Any() ? "valt. Markera kort eller byggen på bordet."
        : "kan inte spelas nu. Välj ett annat kort för att behålla täckningen för ditt bygge.";

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        dealRender?.TrySetResult();

        if (firstRender is false)
        {
            return;
        }

        boardDropReference = DotNetObjectReference.Create(this);
        await Browser.RegisterBoardDropAsync(boardDropReference);
        speed = await Browser.GetGameSpeedAsync();
        playMode = await Browser.GetPlayModeAsync();
        sound = await Browser.GetAsync("sound") is not "false";
        for (var seat = 0; seat < preferences.Length; seat++)
        {
            preferences[seat] = await Browser.GetAsync($"name-{seat}") ?? "";
            var avatar = await Browser.GetAsync($"avatar-{seat}") ?? "";
            avatarChoices[seat] = AvatarOptions.Any(option => option.Key == avatar) ? avatar : "";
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

    private string DefaultName(int seat) => seat < HumanCount ? "Du" : ComputerNames[seat - HumanCount];
    private string Name(int seat) => match is null ? string.IsNullOrWhiteSpace(preferences[seat]) ? DefaultName(seat) : preferences[seat].Trim() : names[seat];
    private int AvatarIndex(int seat)
    {
        var index = Array.FindIndex(AvatarOptions, option => option.Key == avatarChoices[seat]);

        return index >= 0 ? index : DefaultAvatarIndex(seat);
    }

    private int DefaultAvatarIndex(int seat) => seat < HumanCount ? 0 : Array.FindIndex(AvatarOptions, option => option.Key == DefaultComputerAvatars[seat - HumanCount]);

    private async Task SetAvatarAsync(int seat, string avatar)
    {
        avatarChoices[seat] = avatar;
        await Browser.SaveAsync($"avatar-{seat}", avatar);
    }

    private string SideDetail(int side)
    {
        if (match is null)
        {
            return side < HumanCount ? "Människa" : PlayerStrategies.DisplayName(strategies[side], customStrategy?.Name);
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
    private Task SavePlayModeAsync() => Browser.SavePlayModeAsync(playMode).AsTask();

    private void StartOpeningDraw()
    {
        if (match is not null || openingDraw is not null)
        {
            return;
        }

        for (var seat = 0; seat < playerCount; seat++)
        {
            names[seat] = Name(seat);
        }

        openingDraw = DrawOpeningCards(playerCount);
    }

    private async Task StartAsync()
    {
        if (openingDraw is not { } draw)
        {
            return;
        }

        var startedMatch = new InteractiveGame(playerCount, false, Random, draw.Dealer) { PointTarget = 16 };
        match = startedMatch;
        openingDraw = null;
        history.Clear();
        var winningCard = draw.Rounds[^1].Single(result => result.Seat == draw.Dealer).Card;
        history.Add($"{names[draw.Dealer]} drog {winningCard} och vann hugget.");
        PrepareDeal();
        var animation = AnimateDealAsync();

        for (var seat = 0; seat < playerCount; seat++)
        {
            await Browser.SaveAsync($"name-{seat}", preferences[seat]);
        }

        await animation;

        if (match == startedMatch)
        {
            await ComputerTurnsAsync();
        }
    }

    private async Task NextDealAsync()
    {
        match!.NextDeal();
        PrepareDeal();
        var startedMatch = match;
        await AnimateDealAsync();

        if (match == startedMatch)
        {
            await ComputerTurnsAsync();
        }
    }

    private async Task AnimateDealAsync()
    {
        var render = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dealRender = render;
        StateHasChanged();

        try
        {
            await render.Task;

            if (dealRender == render)
            {
                var shuffle = sound && match!.Deal.Packet == 1 ? Browser.ShuffleAsync() : ValueTask.CompletedTask;
                await Browser.DealAsync(activeTable, speed);
                await shuffle;
            }
        }
        finally
        {
            if (dealRender == render)
            {
                dealRender = null;
                StateHasChanged();
            }
        }
    }

    private void PrepareDeal()
    {
        undoState = null;
        firstTurnOfDeal = true;
        lastComputerMoves.Clear();
        var game = match!;
        coachFeedback = null;
        coachObservation = playMode is PlayMode.Coach ? (CardText)$"{Name(game.Seat(game.Deal.Dealer))} delar ut. {Name(game.CurrentSeat)} börjar given." : null;
        boardSlots.Clear();
        placedEntries.Clear();
        boardSlots.AddRange(game.Deal.Table);
        opponents = strategies.Take(playerCount).Select(name => PlayerStrategies.Create(name, game.Deal.PlayerCount, customStrategy)).ToArray();
        history.Insert(0, $"Giv {game.DealNumber}. {names[game.Seat(game.Deal.Dealer)]} delar ut.");
    }

    private int OpenCardSlot()
    {
        var slot = boardSlots.IndexOf(null);

        return slot < 0 ? boardSlots.Count : slot;
    }

    private void UpdateBoardSlots(IReadOnlyList<TableEntry> table)
    {
        foreach (var build in table.Where(entry => entry.IsBuild && boardSlots.Contains(entry) is false && placedEntries.ContainsKey(entry) is false))
        {
            var anchor = boardSlots.OfType<TableEntry>().Concat(placedEntries.Keys)
                .First(entry => entry.IsBuild && entry.Owner == build.Owner && entry.Value == build.Value && entry.Cards[0] == build.Cards[0]);
            ReplaceBoardEntry(anchor, build);
        }

        foreach (var entry in placedEntries.Keys.Where(entry => table.Contains(entry) is false).ToArray())
        {
            placedEntries.Remove(entry);
        }

        var lastBuild = boardSlots.FindLastIndex(entry => entry is { IsBuild: true } && table.Contains(entry));
        boardSlots.RemoveRange(lastBuild + 1, boardSlots.Count - lastBuild - 1);
        var looseCards = new Queue<TableEntry>(table.Where(entry => entry.IsBuild is false && placedEntries.ContainsKey(entry) is false));

        for (var slot = 0; slot < boardSlots.Count; slot++)
        {
            if (boardSlots[slot] is not { IsBuild: true } entry || table.Contains(entry) is false)
            {
                boardSlots[slot] = looseCards.TryDequeue(out var card) ? card : null;
            }
        }

        boardSlots.AddRange(looseCards);
    }

    private void ReplaceBoardEntry(TableEntry previous, TableEntry next)
    {
        if (placedEntries.Remove(previous, out var position))
        {
            placedEntries.Add(next, position);
        }
        else
        {
            boardSlots[boardSlots.IndexOf(previous)] = next;
        }
    }

    private void ChooseCard(Card card)
    {
        if (playMode is PlayMode.Tips)
        {
            moveHint = null;
        }

        offeredMoves = [];
        handCard = handCard == card ? null : card;
    }

    private void ToggleEntry(int index) => SelectEntries(selection ^ (1UL << index));
    private void ClearSelection()
    {
        moveHint = null;
        SelectEntries(0);
    }

    private void SelectEntries(ulong entries)
    {
        if (playMode is PlayMode.Tips)
        {
            moveHint = null;
        }

        offeredMoves = [];
        selection = entries;
    }

    private void StartDrag(Card card)
    {
        SelectEntries(handCard is { } previous && previous != card ? 0 : selection);
        handCard = card;
    }

    [JSInvokable]
    public Task PlayDroppedCardOnEntry(int suit, int rank, int index) =>
        RenderBoardDropAsync(() => DropOnEntryAsync(new Card((Suit)suit, rank), index));

    private Task DropOnEntryAsync(Card card, int index)
    {
        if (CanChoose is false)
        {
            return Task.CompletedTask;
        }

        var deal = match!.Deal;

        if ((uint)index >= deal.Table.Count || deal.Hand(deal.CurrentPlayer).Contains(card) is false)
        {
            return Task.CompletedTask;
        }

        StartDrag(card);
        selection |= 1UL << index;
        var moves = deal.MatchingMoves(card, selection).Take(2).ToArray();

        if (ShowHints is false)
        {
            if (moves.Length == 0)
            {
                offeredMoves = deal.BuildCompletions(card, selection).OrderBy(move => move.BuildValue).ThenBy(move => move.Selection).ToArray();

                return offeredMoves.Length == 1 ? PlayHumanAsync(offeredMoves[0]) : Task.CompletedTask;
            }

            return moves.Length == 1 ? PlayHumanAsync(moves[0]) : Task.CompletedTask;
        }

        var immediateBuilds = moves.Where(move => move.Kind is MoveKind.Build).Select(deal.PreviewBuild).ToArray();
        offeredMoves = MovesAddingOneEntry(card)
            .Concat(CaptureExtensions)
            .Distinct()
            .Where(move => move.Kind is not MoveKind.Build || immediateBuilds.Any(build => build.Value == move.BuildValue && build.Cards.SequenceEqual(deal.PreviewBuild(move).Cards)) is false)
            .OrderBy(move => move.Kind)
            .ThenBy(move => move.BuildValue)
            .ToArray();

        if (deal.Hand(deal.CurrentPlayer).Count == 1 && moves.All(move => move.Kind is MoveKind.Capture))
        {
            var largerMoves = CardMoves.Where(move => move.Selection != selection && (move.Selection & selection) == selection);
            var alternatives = offeredMoves.Concat(largerMoves).ToArray();

            if (alternatives.All(move => move.Kind == MoveKind.Capture))
            {
                var combinedSelection = alternatives.Aggregate(selection, (combined, move) => combined | move.Selection);
                var capture = new Move(card, MoveKind.Capture, combinedSelection);

                if (deal.MatchingMoves(card, combinedSelection).Contains(capture))
                {
                    return PlayHumanAsync(capture);
                }

                if (moves.Length == 0)
                {
                    offeredMoves = alternatives.Distinct().ToArray();
                }
            }
        }

        return moves.Length == 1 && offeredMoves.Length == 0 ? PlayHumanAsync(moves[0]) : Task.CompletedTask;
    }

    private IEnumerable<Move> MovesAddingOneEntry(Card card)
    {
        var deal = match!.Deal;

        return Enumerable.Range(0, deal.Table.Count)
            .Select(index => 1UL << index)
            .Where(entry => (selection & entry) == 0)
            .SelectMany(entry => deal.MatchingMoves(card, selection | entry));
    }

    private Task TrailAsync() => CanTrail && handCard is { } card
        ? TrailCardAsync(card)
        : Task.CompletedTask;

    private Task TrailCardAsync(Card card) => PlayHumanAsync(new Move(card, MoveKind.Trail));

    private Task PlayDoubleClickedCardAsync(Card card)
    {
        if (ShowHints is false || CanChoose is false)
        {
            return Task.CompletedTask;
        }

        var deal = match!.Deal;
        var selectedCapture = new Move(card, MoveKind.Capture, selection);

        if (selection is not 0 && deal.MatchingMoves(card, selection).Contains(selectedCapture))
        {
            return PlayHumanAsync(selectedCapture);
        }

        var captures = deal.MoveCandidates.Where(move => move.Card == card && move.Kind is MoveKind.Capture).Distinct().ToArray();
        var matchingCaptures = captures.Where(move => (move.Selection & selection) == selection).ToArray();

        SelectEntries(matchingCaptures.Length > 0 ? selection : 0);
        handCard = card;
        offeredMoves = matchingCaptures.Length > 0 ? matchingCaptures : captures;

        if (offeredMoves.Length == 1)
        {
            return PlayHumanAsync(offeredMoves[0]);
        }

        return CanLayOut(card) ? TrailCardAsync(card) : Task.CompletedTask;
    }

    [JSInvokable]
    public Task LayOutDroppedCard(int suit, int rank, int x, int y) =>
        RenderBoardDropAsync(() => PlayHumanAsync(new Move(new Card((Suit)suit, rank), MoveKind.Trail), new BoardPosition(x, y)));

    [JSInvokable]
    public Task MoveBoardEntry(int index, int x, int y) => InvokeAsync(() =>
    {
        if (CanChoose is false || (uint)index >= match!.Deal.Table.Count)
        {
            return;
        }

        var entry = match.Deal.Table[index];

        if (entry.IsBuild && match.Seat(entry.Owner) >= HumanCount)
        {
            return;
        }

        var slot = boardSlots.IndexOf(entry);

        if (slot >= 0)
        {
            boardSlots[slot] = null;
        }

        placedEntries[entry] = new BoardPosition(x, y);
        StateHasChanged();
    });

    private Task RenderBoardDropAsync(Func<Task> drop) => InvokeAsync(async () =>
    {
        var play = drop();
        StateHasChanged();
        await play;
        StateHasChanged();
    });

    private Move? Suggest(MoveKind kind) => CardMoves.Where(move => move.Kind == kind)
        .OrderByDescending(move => BitOperations.PopCount(move.Selection & selection))
        .ThenByDescending(move => BitOperations.PopCount(move.Selection))
        .Select(move => (Move?)move)
        .FirstOrDefault();

    private string MoveLabel(Move move) => move.Kind == MoveKind.Capture ? "Ta in" : $"Bygg till {BuildDescription(move)}";

    private CardText AdditionalMoveLabel(Move move) => selection == 0 ? (CardText)$"{MoveLabel(move)} {BoardCardLabels(move.Selection)}"
        : (CardText)$"{MoveLabel(move)} inklusive {BoardCardLabels(move.Selection & ~selection)}";

    private CardText BoardCardLabels(ulong entries)
    {
        var labels = MoveRules.SelectedIndices(entries).Select(index => match!.Deal.Table[index])
            .Select(entry => entry.IsBuild ? (CardText)$"bygget på {entry.Value}" : (CardText)$"{entry.Cards[0]}");

        return $"{labels}";
    }

    private void ShowMoveHint()
    {
        if (ShowHints is false || CanChoose is false)
        {
            return;
        }

        var deal = match!.Deal;
        var strategy = new WeightedStrategy(PlayerStrategies.OptimizedFor(deal.PlayerCount));
        moveHint = deal.ChooseMove(strategy, new Random(0));
    }

    private CardText HintDescription(Move move) => move.Kind switch
    {
        MoveKind.Trail => (CardText)$"Lägg ut {move.Card}.",
        MoveKind.Capture => (CardText)$"Ta in {BoardCardLabels(move.Selection)} med {move.Card}.",
        _ => (CardText)$"Bygg till {BuildDescription(move)} med {move.Card} och {BoardCardLabels(move.Selection)}."
    };

    private string BuildDescription(Move move)
    {
        var build = match!.Deal.PreviewBuild(move);

        return build.Parts == 1 ? $"{build.Value}" : $"{build.Parts} × {build.Value}";
    }

    private async Task PlayHumanAsync(Move move, BoardPosition? position = null)
    {
        if (CanChoose is false || match!.Deal.MatchingMoves(move.Card, move.Selection).Contains(move) is false)
        {
            return;
        }

        var playedMatch = match!;

        undoState = AllowsUndo ? new UndoState(playedMatch.Copy(), history.Count, lastComputerMoves.ToArray(), firstTurnOfDeal, boardSlots.ToArray(), placedEntries.ToArray(), coachFeedback, coachObservation) : null;
        await PlayAsync(move, position);

        if (match == playedMatch)
        {
            await ComputerTurnsAsync();
        }
    }

    private void UndoMove()
    {
        if (AllowsUndo is false || dealRender is not null || undoState is not { } previous)
        {
            return;
        }

        CancelTurns();
        match = previous.Match;
        boardSlots.Clear();
        boardSlots.AddRange(previous.BoardSlots);
        placedEntries.Clear();

        foreach (var (entry, position) in previous.PlacedEntries)
        {
            placedEntries.Add(entry, position);
        }

        history.RemoveRange(0, history.Count - previous.HistoryCount);
        lastComputerMoves.Clear();

        foreach (var (seat, move) in previous.ComputerMoves)
        {
            lastComputerMoves.Add(seat, move);
        }

        firstTurnOfDeal = previous.FirstTurnOfDeal;
        coachFeedback = previous.CoachFeedback;
        coachObservation = previous.CoachObservation;
        undoState = null;
        computerPreview = null;
        resolvingComputerMove = false;
        handCard = null;
        ClearSelection();
    }

    private async Task PlayAsync(Move move, BoardPosition? position = null)
    {
        var buildDescription = move.Kind == MoveKind.Build ? BuildDescription(move) : "";
        var game = match!;
        var packet = game.Deal.Packet;
        TableEntry? buildAnchor = null;

        if (move.Kind is MoveKind.Build)
        {
            var preview = game.Deal.PreviewBuild(move);
            buildAnchor = game.Deal.Table.FirstOrDefault(entry => entry.Owner == preview.Owner && entry.Value == preview.Value && preview.Cards.Contains(entry.Cards[0]))
                ?? MoveRules.SelectedIndices(move.Selection).Select(index => game.Deal.Table[index]).OrderByDescending(entry => entry.IsBuild).ThenBy(boardSlots.IndexOf).First();
        }

        var feedback = playMode is PlayMode.Coach && IsHumanTurn ? MoveCoach.Assess(game.Deal, move, HintDescription, BuildsLeftByOpponents(game)) : null;
        var buildsBeforeMove = playMode is PlayMode.Coach && IsHumanTurn is false ? game.Deal.Table.Where(entry => entry.IsBuild).ToArray() : [];
        var result = game.Play(move);

        if (buildAnchor is not null && game.Deal.Table.LastOrDefault() is { IsBuild: true } build)
        {
            ReplaceBoardEntry(buildAnchor, build);
        }
        else if (position is not null && game.Deal.Table.LastOrDefault() is { IsBuild: false } looseCard && looseCard.Cards[0] == move.Card)
        {
            placedEntries.Add(looseCard, position);
        }

        UpdateBoardSlots(game.Deal.Table);
        CardText action = move.Kind switch
        {
            MoveKind.Trail => (CardText)$"lade ut {move.Card}",
            MoveKind.Capture => (CardText)$"tog in {result.Cards.Where(card => card != move.Card)} med {move.Card}",
            _ => (CardText)$"byggde till {buildDescription} med {result.Cards}"
        };
        var sweepDescription = result.SweepCancelled ? " Tabbe! En tabbe per spelare kvittades." : result.Sweep ? " Tabbe!" : "";
        history.Insert(0, $"{names[result.Player]} {action}.{sweepDescription}");

        if (playMode is PlayMode.Coach)
        {
            var observation = CoachObservation(result, buildDescription);

            if (feedback is not null)
            {
                coachFeedback = MoveCoach.AfterPlay(feedback, result);

                if (feedback.Grade is CoachGrade.Forced && result.Sweep)
                {
                    observation = null;
                }
            }
            else if (coachFeedback is { AwaitingReply: true } pending)
            {
                coachFeedback = MoveCoach.AfterReply(pending, result, names[result.Player]);

                if (result.Sweep && pending.Grade is CoachGrade.Forced)
                {
                    observation = null;
                }
            }

            var dealUpdate = game.Deal.Finished ? "Given är klar." : game.Deal.Packet > packet ? "Fyra nya kort på handen." : "";
            coachObservation = observation is null ? (CardText)dealUpdate : (CardText)$"{observation}{(dealUpdate.Length > 0 ? $" {dealUpdate}" : "")}";
        }

        if (result.Player >= HumanCount)
        {
            var moveLabel = move.Kind switch
            {
                MoveKind.Capture => "Tog in",
                MoveKind.Build => $"Byggde till {buildDescription}",
                _ => "Lade ut"
            };
            lastComputerMoves[result.Player] = new ComputerMove(result, moveLabel, packet, buildsBeforeMove);
        }

        if (result.RemainingCardsRecipient is int recipient)
        {
            history.Insert(0, $"{names[recipient]} fick bordets återstående kort: {result.RemainingCards}.");
        }

        firstTurnOfDeal = false;
        handCard = null;
        ClearSelection();

        var moveSound = sound
            ? (result.Sweep ? Browser.PlaySweepAsync() : Browser.PlayAsync(move.Kind == MoveKind.Capture))
            : ValueTask.CompletedTask;

        if (game.Deal.Packet > packet)
        {
            await AnimateDealAsync();
        }

        await moveSound;
    }

    private IEnumerable<TableEntry> BuildsLeftByOpponents(InteractiveGame game)
    {
        var deal = game.Deal;
        var opponents = Enumerable.Range(0, deal.PlayerCount).Where(seat => seat != deal.CurrentPlayer).Select(game.Seat);

        return deal.Table.Where(entry => entry.Owner == deal.CurrentPlayer && opponents.All(seat =>
            lastComputerMoves.TryGetValue(seat, out var reply) && reply.Packet == deal.Packet && reply.BuildsBeforeMove.Contains(entry)));
    }

    private CardText? CoachObservation(TurnResult result, string buildDescription)
    {
        var player = result.Player < HumanCount ? "Du" : names[result.Player];

        if (result.SweepCancelled)
        {
            return $"{player} tömde bordet. En tabbe per spelare kvittades.";
        }

        if (result.Player < HumanCount)
        {
            return null;
        }

        var points = result.Cards.Sum(card => card.Points);

        return result.Move.Kind switch
        {
            MoveKind.Capture when result.Sweep => $"{player} tömde bordet och tog en tabbe.",
            MoveKind.Capture when points > 0 => $"{player} säkrade {points} poäng i värdekort.",
            MoveKind.Capture => (CardText)$"{player} tog in {result.Cards.Count} kort med {result.Move.Card}.",
            MoveKind.Build => $"{player} byggde till {buildDescription}. Håll utkik efter chansen att ta bygget.",
            _ when result.Move.Card.Points > 0 => (CardText)$"{player} lade ut poängkortet {result.Move.Card}. Det går att plocka upp om du har rätt kort.",
            _ => (CardText)$"{player} lade ut {result.Move.Card}."
        };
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
                if (speed is GameSpeed.Direct)
                {
                    await PlayAsync(match.Deal.ChooseMove(opponents[match.CurrentSeat], Random));
                    continue;
                }

                var (pause, preview, transition) = speed switch
                {
                    GameSpeed.Slow => (650, firstTurnOfDeal ? 3200 : 2800, 400),
                    GameSpeed.Fast => (firstTurnOfDeal ? 100 : 20, firstTurnOfDeal ? 650 : 250, 110),
                    _ => (300, firstTurnOfDeal ? 1400 : 850, 210)
                };
                computerPreviewSpeed = speed;
                StateHasChanged();
                await Task.Delay(pause, source.Token);
                var move = match.Deal.ChooseMove(opponents[match.CurrentSeat], Random);
                computerPreview = move;
                StateHasChanged();

                if (move.Kind == MoveKind.Trail)
                {
                    await Task.Delay(preview, source.Token);
                }
                else
                {
                    await Task.Delay(preview - transition, source.Token);
                    resolvingComputerMove = true;
                    StateHasChanged();
                    await Task.Delay(transition, source.Token);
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

    private async Task SetSpeedAsync(GameSpeed selectedSpeed)
    {
        speed = selectedSpeed;
        await Browser.SaveGameSpeedAsync(speed);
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
        CancelTurns();
        match = null;
        openingDraw = null;
        undoState = null;
        coachFeedback = null;
        coachObservation = null;
        handCard = null;
        computerPreview = null;
        resolvingComputerMove = false;
        lastComputerMoves.Clear();
        boardSlots.Clear();
        placedEntries.Clear();
        ClearSelection();
        confirmReset = false;
        showHistory = false;
    }

    public void Dispose()
    {
        CancelTurns();
        boardDropReference?.Dispose();
    }

    private void CancelTurns()
    {
        computerTurns?.Cancel();
        computerTurns = null;
        var render = dealRender;
        dealRender = null;
        render?.TrySetResult();
    }
}
