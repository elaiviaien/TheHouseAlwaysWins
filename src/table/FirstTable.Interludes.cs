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

    private bool CanOpenLuckGame => !_paused && !_shiftFinished && _luck is not null && !_luckGameUsedThisRound &&
        (_roundSettled || !_roundActive) && _interlude is null;

    private void OpenOptionalLuck(string id)
    {
        if (!CanOpenLuckGame)
            return;

        int seed = unchecked(Seed * 397 + _shiftIndex * 101 + _completedRounds);
        const int guest = 0;
        var random = new SeededRandom(seed);
        LuckGameOverlay game = id == "slot"
            ? new LuckGameOverlay(_luck!.DealerLuck, _luckGames!.SlotSymbolCount,
                () => LuckMinigameEffects.SpinSlotMachine(_luck, LuckTarget.Dealer, _luckGames, random))
            : new LuckGameOverlay(GuestLabel(guest), _luck!.LuckOfGuest(guest),
                heads => LuckMinigameEffects.FlipCoin(_luck, LuckTarget.Guests, heads, _luckGames!, random, guest));
        game.Closed += CloseInterlude;
        game.Played += () =>
        {
            _luckGameUsedThisRound = true;
            _cause = _luck!.Snapshot().LastReason;
            if (PracticeTableMode is null)
                SaveCheckpoint();
            SfxRequested?.Invoke("chips");
        };
        PresentInterlude(game);
    }

    private bool CanPrepareTrick(CasinoGameType type) =>
        !_paused && _shiftStarted && !_shiftFinished && _roundActive && !_roundSettled && _interlude is null && _activeGame == type;

    internal int TrickSeed(int attempt) => unchecked(Seed * 397 + _shiftIndex * 101 + _completedRounds * 17 + attempt);

    private void OpenTrick(MicroInput exercise, string title, string resumeText, Action onSuccess, string? exposureEvent = null)
    {
        int attempt = ++_trickAttempts;
        int seed = TrickSeed(attempt);
        var game = new MicroChallengeOverlay(exercise, title, seed, inShift: true, successAction: resumeText,
            recordFailure: exposed =>
            {
                string eventType = exposed && exposureEvent is not null ? exposureEvent : "micro-challenge-fail";
                return RecordTrickFailure(eventType, $"exercise-{_shiftIndex}-{_completedRounds}-{attempt}", "Вправу не пройдено.");
            }, assisted: ExtendedTiming, easyBounce: _activeGame == CasinoGameType.Dice);
        game.SfxRequested += ForwardInterludeSound;
        game.Closed += () =>
        {
            if (_interlude != game)
                return;
            if (game.Result is true)
                onSuccess();
            CloseInterlude();
        };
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
