using Godot;
using House.Clients;
using House.Core;
using House.Core.Modes;
using House.Risk;
using House.Screens;
using House.Table.Logic;

namespace House.Table;

public partial class FirstTable : PanelContainer
{
    private static readonly string[] DiceRimNames = { "лівий", "дальній", "правий" };
    private static readonly DieOrientation[] DiceRimFaces =
    {
        DieOrientation.Standard, DieOrientation.Standard.Turn(DieTurn.North),
        DieOrientation.Standard.Turn(DieTurn.North).Turn(DieTurn.North)
    };

    [Export] public int Seed { get; set; } = 19;

    public event Action? ExitToMenuRequested;
    public event Action<ShiftCheckpoint>? CheckpointSaved;
    public event Action<string>? SfxRequested;

    public bool ExtendedTiming { get; set; }
    public CasinoGameType? PracticeTableMode { get; set; }
    public bool IsTraining { get; set; }
    private bool ShowGuidance => IsTraining || PracticeTableMode is not null;
    private bool HasNextShift => !IsTraining && PracticeTableMode is null &&
        _progression is not null && _shiftIndex + 1 < _progression.Shifts.Length;

    // Shift progression & config
    private ShiftProgressionConfig? _progression;
    private ShiftGuestRoster? _roster;
    private int _shiftIndex;
    private string _shiftName = "";
    private int _roundLimit;
    private int _completedRounds;
    private decimal _profitTarget;
    private decimal _shiftProfit;
    private bool _shiftFinished;
    private bool _shiftStarted;
    private CasinoGameType[] _playlist = Array.Empty<CasinoGameType>();

    // Core / Risk / Clients / Logic
    private EconomySettings? _economy;
    private DealerLedger _ledger = new();
    private MoneyReport? _report;
    private LuckState? _luck;
    private LuckGamesSettings? _luckGames;
    private RiskService? _risk;
    private ShiftRiskBalance? _riskBalance;
    private RiskRecoveryTracker? _recovery;
    private RiskAlertThresholds? _alerts;
    private RegularClient[] _guests = Array.Empty<RegularClient>();
    private GuestSettings[] _guestSettings = Array.Empty<GuestSettings>();
    private string[] _guestNames = Array.Empty<string>();
    private TableBetSettings? _tableBetSettings;
    private IRandom _rng = new SeededRandom(19);
    private IRandom _bets = new SeededRandom(~19);

    // Active round state
    private CasinoGameType _activeGame = CasinoGameType.Blackjack;
    private BlackjackRound? _bjRound;
    private RouletteGame? _roulette;
    private RouletteInfluencePlanner? _wheelPlanner;
    private WheelInputRules? _wheelRules;
    private WheelManipulation? _wheelManip;
    private bool _magnetHeld;
    private int _selectedPocketIndex;
    private int _recommendedPocketIndex;
    private List<(int Seat, RouletteBet Bet)> _rouletteSeatBets = new();
    private RouletteResult? _lastRouletteResult;

    private DiceInfluenceRules? _diceRules;
    private DiceBouncePlanner? _dicePlanner;
    private DiceInputRules? _diceInputRules;
    private DiceThrowControl? _diceThrow;
    private bool _diceHeld;
    private int _selectedRim;
    private DieOrientation _dieOrientation = DieOrientation.Standard;
    private List<(int Seat, GuestDiceBet Bet)> _diceSeatBets = new();
    private bool _roundActive;
    private bool _roundSettled;

    // Feedback & UI state
    private IReadOnlyList<Settlement>? _lastBjPayouts;
    private decimal _lastRoundProfit;
    private Card? _peekedBottom;
    private bool _exposedThisRound;
    private bool _luckGameUsedThisRound;
    private string _cause = "";
    private string _roundLog = "";
    private bool _paused;

    public bool IsShiftStarted => _shiftStarted;
    public int CurrentShiftIndex => _shiftIndex;
    public int CompletedRounds => _completedRounds;
    public bool IsShiftFinished => _shiftFinished;
    public CasinoGameType ActiveGame => _activeGame;

    public override void _Ready()
    {
        BindTableLayout();
        EnsureConfigsLoaded();
        Render();
        _advance.GrabFocus();
    }

    public override void _Process(double delta)
    {
        if (_interlude is not null || _paused || !_shiftStarted || _shiftFinished)
            return;

        if (_magnetQualified && _roundActive && !_roundSettled && _activeGame == CasinoGameType.Roulette && _wheelManip is { Result: null })
        {
            _wheelManip.Tick(delta, _magnetHeld, _paused);
            ShowMagnetPlanning();
        }

        if (_diceQualified && _roundActive && !_roundSettled && _activeGame == CasinoGameType.Dice && _diceThrow is { Result: null })
        {
            _diceThrow.Tick(delta, _diceHeld, _paused);
            ShowDicePlanning();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut)
            _magnetHeld = _diceHeld = false;
    }

    public override void _Input(InputEvent input)
    {
        if (_interlude is not null || _detailsDialog.Visible || _diceRulesDialog.Visible || _luckHelpDialog.Visible ||
            input is not InputEventKey { Keycode: Key.Space } key)
            return;

        // Own both press and release so the focused button cannot advance a second time.
        GetViewport().SetInputAsHandled();
        if (key.Pressed && !key.Echo && !_paused)
            Advance();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (_interlude is not null || _luckHelpDialog.Visible)
            return;

        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false } && _shiftStarted)
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
        }
    }

    public void TogglePause()
    {
        if (!_shiftStarted || _shiftFinished)
            return;
        _paused = !_paused;
        _magnetHeld = false;
        _diceHeld = false;
        foreach (var cv in _cardViews.Values)
            cv.SetPaused(_paused);
        _handActor.SetPaused(_paused);
        _wheelView.SetPaused(_paused);
        _diceActor.SetPaused(_paused);
        foreach (var stack in _chipStacks)
            stack.SetPaused(_paused);
        Render();
        (_paused ? _pause : _advance).GrabFocus();
    }

    public void Advance()
    {
        if (_paused || _interlude is not null)
            return;

        EnsureConfigsLoaded();

        if (!_shiftStarted)
        {
            StartNewCampaign(0);
            return;
        }

        if (_shiftFinished)
        {
            if (!HasNextShift)
            {
                ExitToMenuRequested?.Invoke();
                return;
            }
            BeginShift(_shiftIndex + 1, 0m, 0, _luck?.DealerLuck, _luck?.ClientLuck, _risk?.Boss ?? 0, _risk?.Crowd ?? 0);
            Render();
            return;
        }

        if (!_roundActive || _roundSettled)
        {
            StartNextRound();
            Render();
            return;
        }

        switch (_activeGame)
        {
            case CasinoGameType.Blackjack:
                StepBlackjack();
                break;
            case CasinoGameType.Roulette:
                SettleRoulette();
                break;
            case CasinoGameType.Dice:
                SettleDice(useBounce: false);
                break;
        }

        Render();
    }

    private void PeekBottom()
    {
        if (!CanPrepareTrick(CasinoGameType.Blackjack) || _bjRound is not { Phase: RoundPhase.BetsClosed or RoundPhase.ClientTurns } round)
            return;
        OpenTrick("Підглянути нижню карту", "Підглянути", () =>
        {
            _peekedBottom = round.PeekBottomCard();
            _handActor.PlayPeek(DeckPosition);
            _cause = "Підглядання вдалося. Нижню карту видно біля колоди.";
            SfxRequested?.Invoke("card");
        });
    }

    private void MoveBottomToTop()
    {
        if (!CanPrepareTrick(CasinoGameType.Blackjack) || _bjRound is not { Phase: RoundPhase.BetsClosed or RoundPhase.ClientTurns } round)
            return;
        OpenTrick("Перекласти нижню карту нагору", "Перекласти карту", () =>
        {
            round.MoveBottomCardToTop();
            _knownTopCard = _peekedBottom;
            _peekedBottom = null;
            _handActor.PlaySwap(DeckPosition);
            _cause = "Нижню карту перекладено нагору.";
            SfxRequested?.Invoke("deck");
        });
    }

    private void AttemptSwap()
    {
        if (!CanPrepareTrick(CasinoGameType.Blackjack) || _bjRound is not { Phase: RoundPhase.ClientTurns } round)
            return;
        int seat = round.Snapshot().ActiveSeat!.Value;
        OpenTrick($"Підміна карти · {GuestLabel(seat)}", "Підмінити карту", () =>
        {
            round.ActWithBottomCard(seat);
            _peekedBottom = null;
            _cause = $"Підміна вдалася. {GuestLabel(seat)} отримує нижню карту.";
            RecordQuietTrick();
            SfxRequested?.Invoke("success");
        }, exposureEvent: "failed-swap");
    }

    private void PrepareMagnet()
    {
        if (!CanPrepareTrick(CasinoGameType.Roulette) || _magnetQualified)
            return;
        OpenTrick("Підготувати магніт", "До колеса", () =>
        {
            _magnetQualified = true;
            _cause = ShowGuidance ? "Магніт підготовлено. Стежте за підказкою біля колеса." : "Магніт підготовлено.";
            ShowMagnetPlanning();
        });
    }

    private void PrepareDice()
    {
        if (!CanPrepareTrick(CasinoGameType.Dice) || _diceQualified)
            return;
        OpenTrick("Підготувати керований відскок", "До костей", () =>
        {
            _diceQualified = true;
            _cause = "Відскок готовий.";
            ShowDicePlanning();
        });
    }

    private void SelectRouletteSector(int index)
    {
        if (!CanPrepareTrick(CasinoGameType.Roulette) || _magnetQualified || _wheelRules is null)
            return;
        _selectedPocketIndex = index;
        _wheelManip = new WheelManipulation(_wheelRules, WheelTool.Magnet, _selectedPocketIndex, radius: MagnetRadius, assisted: ExtendedTiming);
        ShowMagnetPlanning();
        Render();
    }

    private void ShowMagnetPlanning()
    {
        if (_wheelManip is not { } gesture)
            return;

        _wheelView.ConfigurePlanning(_selectedPocketIndex, MagnetRadius, gesture, _magnetQualified);
        UpdateMagnetImpact(gesture);
    }

    private void SelectDiceRim(int rim)
    {
        if (!CanPrepareTrick(CasinoGameType.Dice) || _diceQualified || _diceInputRules is null || rim == _selectedRim)
            return;
        _selectedRim = rim;
        _dieOrientation = DiceRimFaces[rim];
        _diceThrow = new DiceThrowControl(_diceInputRules, rim, assisted: ExtendedTiming);
        ShowDicePlanning();
        Render();
    }

    private void ShowDicePlanning()
    {
        if (_diceThrow is { } aim && _diceInputRules is { } rules)
            _diceActor.SetAimState(aim.Rim, _dieOrientation.Top, (float)aim.Power, (float)aim.IdealPower,
                (float)aim.ReleaseBand, aim.Power >= rules.ExposurePower, _diceHeld, _diceQualified);
    }

    private void ReleaseDice()
    {
        bool wasHeld = _diceHeld;
        _diceHeld = false;
        if (wasHeld && _diceQualified && CanPrepareTrick(CasinoGameType.Dice))
        {
            SettleDice(useBounce: true);
            Render();
        }
    }

    private void AddCause(RiskChange? change)
    {
        if (change is { BossDelta: not 0 } or { CrowdDelta: not 0 })
        {
            string formatted = RiskSummary.FormatChange(change);
            _cause = string.IsNullOrEmpty(_cause) ? formatted : $"{_cause} · {formatted}";
        }
    }
}
