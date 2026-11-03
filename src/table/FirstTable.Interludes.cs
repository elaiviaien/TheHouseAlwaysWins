using Godot;
using House.Clients;
using House.Core;
using House.Risk;
using House.Screens;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable
{
    private Control? _interlude;
    private int _trickAttempts;
    private bool _magnetQualified;
    private bool _diceQualified;
    private Button _exerciseButton = null!;
    private TableExercise[] _exerciseOrder = Array.Empty<TableExercise>();
    private SeededRandom _trickRandom = null!;
    private TableExercise[] _trickOrder = Array.Empty<TableExercise>();
    private int _nextTrickExercise;
    internal TableExercise? NextTrickExerciseForTest { get; set; }

    internal TableExercise RoundExercise
    {
        get
        {
            int completed = _progression!.Shifts.Take(_shiftIndex).Sum(shift => shift.RoundLimit) + _completedRounds;
            return _exerciseOrder[completed % _exerciseOrder.Length];
        }
    }

    private void OpenRoundExercise()
    {
        if (PracticeTableMode is not null || !_shiftStarted || _shiftFinished || _paused || _interlude is not null ||
            _roundActive && !_roundSettled)
            return;

        PresentInterlude(RoundExercise.Open(TrickSeed(0), ExtendedTiming, _ => CloseInterlude(), ForwardInterludeSound, "До столу"));
    }

    private bool CanOpenLuckGame => !_paused && !_shiftFinished && _luck is not null && !_luckGameUsedThisRound &&
        (_roundSettled || !_roundActive) && _interlude is null;

    private void OpenOptionalLuck(string id)
    {
        if (!CanOpenLuckGame)
            return;

        int seed = unchecked(Seed * 397 + _shiftIndex * 101 + _completedRounds);
        var random = new SeededRandom(seed);
        GuestLuckChoice[] guests = Enumerable.Range(0, _guests.Length)
            .Select(seat => new GuestLuckChoice(seat, GuestLabel(seat), _luck!.LuckOfGuest(seat)))
            .ToArray();
        LuckGameOverlay game = id == "slot"
            ? new LuckGameOverlay(_luck!.DealerLuck, _luckGames!.SlotSymbolCount,
                () => LuckMinigameEffects.SpinSlotMachine(_luck, LuckTarget.Dealer, _luckGames, random))
            : new LuckGameOverlay(guests,
                (seat, heads) => LuckMinigameEffects.FlipCoin(_luck!, LuckTarget.Guests, heads, _luckGames!, random, seat));
        game.Closed += CloseInterlude;
        game.Played += () =>
        {
            _luckGameUsedThisRound = true;
            _cause = _luck!.Snapshot().LastReason;
            _lastLuckChange = _cause;
            SaveCheckpoint();
            SfxRequested?.Invoke("chips");
        };
        PresentInterlude(game);
    }

    private bool CanPrepareTrick(CasinoGameType type) =>
        !_paused && _shiftStarted && !_shiftFinished && _roundActive && !_roundSettled && _interlude is null && _activeGame == type;

    internal int TrickSeed(int attempt) => unchecked(Seed * 397 + _shiftIndex * 101 + _completedRounds * 17 + attempt);

    private void StartTrickPool()
    {
        _trickRandom = new SeededRandom(unchecked(Seed ^ _shiftIndex * 811 ^ _completedRounds * 67 ^ 0x7FDE));
        _trickOrder = TableExercise.Shuffle(_trickRandom);
        _nextTrickExercise = 0;
    }

    private TableExercise DrawTrickExercise()
    {
        if (NextTrickExerciseForTest is { } fixture)
        {
            NextTrickExerciseForTest = null;
            return fixture;
        }

        if (_nextTrickExercise == _trickOrder.Length)
        {
            TableExercise previous = _trickOrder[^1];
            _trickOrder = TableExercise.Shuffle(_trickRandom);
            if (_trickOrder[0] == previous)
            {
                int next = 1 + _trickRandom.NextInt(_trickOrder.Length - 1);
                (_trickOrder[0], _trickOrder[next]) = (_trickOrder[next], _trickOrder[0]);
            }
            _nextTrickExercise = 0;
        }
        return _trickOrder[_nextTrickExercise++];
    }

    private void OpenTrick(string title, string resumeText, Action onSuccess, string? exposureEvent = null)
    {
        int attempt = ++_trickAttempts;
        var context = new TrickExercise(title, resumeText, exposed =>
        {
            string eventType = exposed && exposureEvent is not null ? exposureEvent : "micro-challenge-fail";
            return RecordTrickFailure(eventType, $"exercise-{_shiftIndex}-{_completedRounds}-{attempt}", "Вправу не пройдено.");
        }, EasyTrace: _activeGame == CasinoGameType.Dice);

        Control game = null!;
        game = DrawTrickExercise().Open(TrickSeed(attempt), ExtendedTiming, result =>
        {
            if (_interlude != game)
                return;
            if (result is true)
                onSuccess();
            CloseInterlude();
        }, ForwardInterludeSound, trick: context);
        PresentInterlude(game);
    }

    private string RecordTrickFailure(string eventType, string eventId, string reason)
    {
        RiskChange? change = _risk!.Apply(eventType, eventId);
        if (change is null)
            return _cause;

        _exposedThisRound = true;
        int before = _luck!.DealerLuck;
        int luckDelta = _luck.RecordDealerMinigame(success: false).DealerLuck - before;
        string feedback = $"Удача круп'є {luckDelta:+0;-0;0} · Підозра гостей {change.CrowdDelta:+0;-0;0}";
        _cause = $"{reason} {feedback}.";
        _lastLuckChange = _cause;
        return feedback;
    }

    private void PresentInterlude(Control overlay)
    {
        _interlude = overlay;
        _stage.ProcessMode = ProcessModeEnum.Disabled;
        overlay.Name = "ShiftInterlude";
        AddChild(overlay);
    }

    private void ForwardInterludeSound(string effect) => SfxRequested?.Invoke(effect);

    private void CloseInterlude()
    {
        if (_interlude is not { } overlay)
            return;

        _interlude = null;
        RemoveChild(overlay);
        overlay.QueueFree();
        _stage.ProcessMode = ProcessModeEnum.Inherit;
        Render();
        _advance.GrabFocus();
    }
}
