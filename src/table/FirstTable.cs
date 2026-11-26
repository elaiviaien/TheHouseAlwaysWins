using System.Text.Json;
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
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    [Export] public int Seed { get; set; } = 19;

    public event Action? ExitToMenuRequested;
    public event Action<ShiftCheckpoint>? CheckpointSaved;
    public event Action<string>? SfxRequested;

    public bool ExtendedTiming { get; set; }
    public CasinoGameType? PracticeTableMode { get; set; }

    // Visual stage nodes
    private Control _stage = null!;
    private GuestPortraitActor[] _portraits = new GuestPortraitActor[3];
    private Panel[] _seatPlates = new Panel[3];
    private Label[] _seatLabels = new Label[3];
    private ChipStackActor[] _chipStacks = new ChipStackActor[3];
    private Control _cardsLayer = null!;
    private readonly Dictionary<string, CardView> _cardViews = new();
    private CardView? _peekCardView;
    private Panel _dealerBadgePanel = null!;
    private Label _dealerTotalBadge = null!;
    private Panel _briefingPanel = null!;
    private Label _briefingBanner = null!;
    private Control _swapGaugeBar = null!;
    private ColorRect _swapQuietRect = null!;
    private ColorRect _swapCursorRect = null!;
    private RouletteWheelView _wheelView = null!;
    private DiceTableActor _diceActor = null!;
    private DealerHandActor _handActor = null!;

    // HUD & controls
    private Label _heading = null!;
    private Label _statsLabel = null!;
    private ProgressBar _bossBar = null!;
    private ProgressBar _crowdBar = null!;
    private Label _bossLabel = null!;
    private Label _crowdLabel = null!;
    private Label _toastLabel = null!;
    private HBoxContainer _trickBar = null!;
    private Button _advance = null!;
    private Button _peek = null!;
    private Button _swap = null!;
    private Button _pause = null!;
    private Button _reorderBtn = null!;
    private Button _magnetBtn = null!;
    private Button _sectorBtn = null!;
    private Button _diceHoldBtn = null!;
    private Button _rimBtn = null!;
    private Button _slotBtn = null!;
    private Button _coinBtn = null!;
    private Button _menuBtn = null!;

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
    private TimingConfig? _timing;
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
    private double _swapCursor;
    private int _swapRepetitions;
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
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        BuildVisualStage();
        EnsureConfigsLoaded();
        Render();
        _advance.GrabFocus();
    }

    private void BuildVisualStage()
    {
        _stage = new Control { ClipContents = true };
        _stage.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_stage);

        // 1. Noir felt table background art
        var bg = new TextureRect
        {
            Texture = NoirTheme.LoadTexture("res://assets/art/reference/table-noir-v1.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        _stage.AddChild(bg);

        // Subtle dark vignette for legibility
        var topShade = new ColorRect { Position = new Vector2(0, 0), Size = new Vector2(1280, 92), Color = new Color("100e17e6"), MouseFilter = MouseFilterEnum.Ignore };
        var botShade = new ColorRect { Position = new Vector2(0, 668), Size = new Vector2(1280, 132), Color = new Color("100e17f2"), MouseFilter = MouseFilterEnum.Ignore };
        var goldLine = new ColorRect { Position = new Vector2(28, 668), Size = new Vector2(1224, 2), Color = new Color("d9a44188"), MouseFilter = MouseFilterEnum.Ignore };
        _stage.AddChild(topShade);
        _stage.AddChild(botShade);
        _stage.AddChild(goldLine);

        // 2. Guest portraits, fixed-height nameplates, and chip stacks (3 seats)
        Color[] chipColors = { new("b03a2e"), new("2e6bb0"), new("2e8b57") };
        float[] seatX = { 240f, 640f, 1040f };
        for (int seat = 0; seat < 3; seat++)
        {
            var portrait = new GuestPortraitActor { Seat = seat, Position = new Vector2(seatX[seat], 158) };
            _stage.AddChild(portrait);
            _portraits[seat] = portrait;

            var plate = new Panel
            {
                Position = new Vector2(seatX[seat] - 155, 232),
                Size = new Vector2(310, 40),
                MouseFilter = MouseFilterEnum.Ignore
            };
            plate.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101ae8"), 0));
            var lbl = new Label
            {
                Position = new Vector2(8, 2),
                Size = new Vector2(294, 36),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipText = true,
                MouseFilter = MouseFilterEnum.Ignore
            };
            lbl.AddThemeFontSizeOverride("font_size", 14);
            lbl.AddThemeColorOverride("font_color", NoirTheme.Cream);
            plate.AddChild(lbl);
            _stage.AddChild(plate);
            _seatPlates[seat] = plate;
            _seatLabels[seat] = lbl;

            var chips = new ChipStackActor { ChipColor = chipColors[seat], Position = new Vector2(seatX[seat] + 122, 336) };
            _stage.AddChild(chips);
            _chipStacks[seat] = chips;
        }

        // 3. Playing cards layer + dealer total badge + swap gauge
        _cardsLayer = new Control { MouseFilter = MouseFilterEnum.Ignore };
        _cardsLayer.SetAnchorsPreset(LayoutPreset.FullRect);
        _stage.AddChild(_cardsLayer);

        _dealerBadgePanel = new Panel
        {
            Position = new Vector2(460, 424),
            Size = new Vector2(360, 30),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _dealerBadgePanel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101ad8"), 0));
        _dealerTotalBadge = new Label
        {
            Position = new Vector2(8, 0),
            Size = new Vector2(344, 30),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _dealerTotalBadge.AddThemeFontSizeOverride("font_size", 15);
        _dealerTotalBadge.AddThemeColorOverride("font_color", NoirTheme.Gold);
        _dealerBadgePanel.AddChild(_dealerTotalBadge);
        _stage.AddChild(_dealerBadgePanel);

        // Swap quiet-window gauge (shown during blackjack client turns)
        _swapGaugeBar = new Control { Position = new Vector2(440, 594), Size = new Vector2(400, 16), Visible = false };
        _swapGaugeBar.AddChild(new ColorRect { Size = new Vector2(400, 16), Color = new Color("12101ae0") });
        _swapQuietRect = new ColorRect { Position = new Vector2(160, 0), Size = new Vector2(88, 16), Color = new Color("d9a441ee") };
        _swapGaugeBar.AddChild(_swapQuietRect);
        _swapCursorRect = new ColorRect { Position = new Vector2(0, -3), Size = new Vector2(6, 22), Color = Colors.White };
        _swapGaugeBar.AddChild(_swapCursorRect);
        _stage.AddChild(_swapGaugeBar);

        // 4. Roulette Wheel & Dice Actors (centered on felt)
        _wheelView = new RouletteWheelView { Position = new Vector2(640, 456), Scale = new Vector2(0.90f, 0.90f), Visible = false };
        _stage.AddChild(_wheelView);

        _diceActor = new DiceTableActor { Position = new Vector2(640, 452), Visible = false };
        _stage.AddChild(_diceActor);

        // 5. Briefing / Shift Summary center card
        _briefingPanel = new Panel
        {
            Position = new Vector2(310, 336),
            Size = new Vector2(660, 180),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _briefingPanel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("111513ec"), 16, NoirTheme.Gold));
        _briefingBanner = new Label
        {
            Position = new Vector2(20, 14),
            Size = new Vector2(620, 152),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _briefingBanner.AddThemeFontSizeOverride("font_size", 20);
        _briefingBanner.AddThemeColorOverride("font_color", NoirTheme.Gold);
        _briefingPanel.AddChild(_briefingBanner);
        _stage.AddChild(_briefingPanel);

        // 6. Dealer animated hands foreground
        _handActor = new DealerHandActor();
        _stage.AddChild(_handActor);

        // 7. Top HUD bar (Heading, Stats, Boss & Crowd ProgressBars)
        _heading = NoirTheme.Heading("The House Always Wins", 22);
        _heading.Position = new Vector2(24, 10);
        _heading.Size = new Vector2(740, 32);
        _stage.AddChild(_heading);

        _statsLabel = NoirTheme.Body("", 14, NoirTheme.Cream);
        _statsLabel.Position = new Vector2(24, 46);
        _statsLabel.Size = new Vector2(740, 36);
        _stage.AddChild(_statsLabel);

        _bossLabel = NoirTheme.Body("Гнів боса: 0/100", 13, new Color("f0b468"));
        _bossLabel.Position = new Vector2(790, 12);
        _bossLabel.Size = new Vector2(210, 20);
        _stage.AddChild(_bossLabel);

        _bossBar = CreateGaugeBar(new Vector2(790, 36), new Vector2(205, 16), new Color("d96b38"));
        _stage.AddChild(_bossBar);

        _crowdLabel = NoirTheme.Body("Підозра: 0/100", 13, new Color("e8d290"));
        _crowdLabel.Position = new Vector2(1015, 12);
        _crowdLabel.Size = new Vector2(245, 20);
        _crowdLabel.ClipText = true;
        _stage.AddChild(_crowdLabel);

        _crowdBar = CreateGaugeBar(new Vector2(1015, 36), new Vector2(240, 16), new Color("c94a4a"));
        _stage.AddChild(_crowdBar);

        // 8. Consequence Toast / Round Result Strip
        var toastPanel = new Panel { Position = new Vector2(28, 628), Size = new Vector2(1224, 32), MouseFilter = MouseFilterEnum.Ignore };
        toastPanel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101ae0"), 0, new Color("554629aa")));
        _toastLabel = new Label
        {
            Position = new Vector2(12, 2),
            Size = new Vector2(1200, 28),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _toastLabel.AddThemeFontSizeOverride("font_size", 14);
        _toastLabel.AddThemeColorOverride("font_color", NoirTheme.Gold);
        toastPanel.AddChild(_toastLabel);
        _stage.AddChild(toastPanel);

        // 9. Bottom Dock (TrickBar + Main Actions)
        var dock = new VBoxContainer { Position = new Vector2(28, 678), Size = new Vector2(1224, 112) };
        dock.AddThemeConstantOverride("separation", 8);
        _stage.AddChild(dock);

        _trickBar = new HBoxContainer();
        _trickBar.AddThemeConstantOverride("separation", 10);
        dock.AddChild(_trickBar);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 10);
        dock.AddChild(actions);

        _advance = NoirTheme.StylePrimary(new Button { Text = "Почати зміну", CustomMinimumSize = new Vector2(0, 48), SizeFlagsHorizontal = SizeFlags.ExpandFill }, 18);
        _peek = NoirTheme.StyleSecondary(new Button { Text = "Підглянути", CustomMinimumSize = new Vector2(138, 48) }, 15);
        _swap = NoirTheme.StyleAccent(new Button { Text = "Підміна", CustomMinimumSize = new Vector2(128, 48) }, 15);
        _pause = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(118, 48) }, 15);
        actions.AddChild(_advance);
        actions.AddChild(_peek);
        actions.AddChild(_swap);
        actions.AddChild(_pause);

        _reorderBtn = AddTrickButton("Перекласти нагору", MoveBottomToTop, accent: false);
        _sectorBtn = AddTrickButton("Сектор: 0", CycleRouletteSector, accent: false);
        _magnetBtn = AddTrickButton("Магніт (тримати)", null, accent: true);
        _magnetBtn.ButtonDown += () => { if (!_paused) _magnetHeld = true; };
        _magnetBtn.ButtonUp += () => { _magnetHeld = false; Render(); };

        _rimBtn = AddTrickButton("Бортик 1 · Грань 1", CycleDiceRim, accent: false);
        _diceHoldBtn = AddTrickButton("Кидок (тримати)", null, accent: true);
        _diceHoldBtn.ButtonDown += () => { if (!_paused) _diceHeld = true; };
        _diceHoldBtn.ButtonUp += () => { _diceHeld = false; Render(); };

        _slotBtn = AddTrickButton("Автомат (удача)", PlaySlotLuck, accent: false);
        _coinBtn = AddTrickButton("Монетка (удача)", PlayCoinLuck, accent: false);
        _menuBtn = AddTrickButton("До меню", () => ExitToMenuRequested?.Invoke(), accent: false);

        _advance.Pressed += Advance;
        _peek.Pressed += PeekBottom;
        _swap.Pressed += AttemptSwap;
        _pause.Pressed += TogglePause;
    }

    private static ProgressBar CreateGaugeBar(Vector2 pos, Vector2 size, Color fill)
    {
        var bar = new ProgressBar { Position = pos, Size = size, MinValue = 0, MaxValue = 100, ShowPercentage = false };
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color("221e28"), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = fill, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
        return bar;
    }

    private Button AddTrickButton(string text, Action? callback, bool accent = false)
    {
        var btn = new Button { Text = text, CustomMinimumSize = new Vector2(0, 38) };
        if (accent)
            NoirTheme.StyleAccent(btn, 14);
        else
            NoirTheme.StyleSecondary(btn, 14);
        if (callback is not null)
            btn.Pressed += callback;
        _trickBar.AddChild(btn);
        return btn;
    }

    public void StartNewCampaign(int shiftIndex = 0, decimal startingWallet = 0m, int? seed = null)
    {
        EnsureConfigsLoaded();
        if (seed is int s)
            Seed = s;
        _ledger = new DealerLedger(startingWallet);
        BeginShift(shiftIndex, 0m, 0, null, null, 0, 0);
        Render();
    }

    public void RestoreCheckpoint(ShiftCheckpoint checkpoint)
    {
        EnsureConfigsLoaded();
        Seed = checkpoint.Seed;
        _ledger = new DealerLedger(checkpoint.DealerBalance);
        BeginShift(checkpoint.ShiftIndex, checkpoint.CasinoProfit, checkpoint.CompletedRounds,
            checkpoint.DealerLuck, checkpoint.ClientLuck, checkpoint.BossAnger, checkpoint.CrowdSuspicion);
        Render();
    }

    public override void _Process(double delta)
    {
        if (_paused || !_shiftStarted || _shiftFinished)
            return;

        if (_timing is not null)
        {
            _swapCursor = (_swapCursor + delta / _timing.SwapDuration) % 1.0;
            if (_swapGaugeBar.Visible)
                _swapCursorRect.Position = new Vector2((float)(_swapCursor * 394.0), -3);
        }

        if (_activeGame == CasinoGameType.Roulette && _wheelManip is { Result: null })
        {
            _wheelManip.Tick(delta, _magnetHeld, _paused);
            _wheelView.ConfigurePlanning(_selectedPocketIndex, (float)_wheelManip.Charge, (float)_wheelManip.Heat, _paused);
        }

        if (_activeGame == CasinoGameType.Dice && _diceThrow is { Result: null })
        {
            _diceThrow.Tick(delta, _diceHeld, _paused);
            _diceActor.SetAimState(_dieOrientation.Top, (float)_diceThrow.Power, (float)_diceThrow.IdealPower, _paused);
        }
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false } && _shiftStarted)
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
        }
        else if (input is InputEventKey { Keycode: Key.Space, Pressed: true, Echo: false } && !_paused)
        {
            Advance();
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
        foreach (var p in _portraits)
            p.SetPaused(_paused);
        foreach (var cv in _cardViews.Values)
            cv.SetPaused(_paused);
        Render();
        (_paused ? _pause : _advance).GrabFocus();
    }

    public void Advance()
    {
        if (_paused)
            return;

        EnsureConfigsLoaded();

        if (!_shiftStarted)
        {
            StartNewCampaign(0);
            return;
        }

        if (_shiftFinished)
        {
            if (PracticeTableMode is not null || _shiftIndex + 1 >= _progression!.Shifts.Length)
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
                SettleDice();
                break;
        }

        Render();
    }

    private void EnsureConfigsLoaded()
    {
        if (_progression is not null)
            return;
        _progression = Read<ShiftProgressionConfig>("core/config/shifts.json");
        _roster = Read<ShiftGuestRoster>("clients/config/shift-guests.json");
        _timing = Read<TimingConfig>("table/config/timing.json");
        _economy = Read<EconomySettings>("core/config/economy.json");
        _luckGames = Read<LuckGamesSettings>("clients/config/luck-games.json");
        _riskBalance = Read<ShiftRiskBalance>("risk/config/shift-balance.json");
        _alerts = Read<RiskAlertThresholds>("risk/config/alerts.json");
        _wheelRules = Read<WheelInputRules>("table/config/wheel-manipulation.json");
        _wheelPlanner = new RouletteInfluencePlanner(Read<RouletteInfluenceRules>("core/config/roulette-influence.json"));
        _diceRules = Read<DiceInfluenceRules>("core/config/dice-influence.json");
        _dicePlanner = new DiceBouncePlanner(_diceRules);
        _diceInputRules = Read<DiceInputRules>("table/config/dice-throw.json");
    }

    private void BeginShift(int shiftIndex, decimal startingProfit, int completedRounds,
        int? dealerLuck, int? guestLuck, int bossAnger, int crowdSuspicion)
    {
        _shiftIndex = Math.Clamp(shiftIndex, 0, _progression!.Shifts.Length - 1);
        ShiftSettings settings = _progression.ForShift(_shiftIndex);
        ShiftGuests shiftGuests = _roster!.ForShift(_shiftIndex);

        _shiftName = shiftGuests.Name;
        _roundLimit = PracticeTableMode is not null ? 3 : settings.RoundLimit;
        _profitTarget = settings.ProfitTarget;
        _completedRounds = Math.Clamp(completedRounds, 0, _roundLimit);
        _shiftProfit = startingProfit;
        _shiftFinished = _completedRounds >= _roundLimit;
        _shiftStarted = true;
        _roundActive = false;
        _roundSettled = false;

        _rng = new SeededRandom(Seed + _shiftIndex * 101);
        _bets = new SeededRandom(~(Seed + _shiftIndex * 101));

        _playlist = PracticeTableMode is CasinoGameType pinned
            ? Enumerable.Repeat(pinned, _roundLimit).ToArray()
            : ShiftGamePlaylist.Generate(_roundLimit, new SeededRandom((Seed + _shiftIndex * 37) ^ 0x5A));

        _guestSettings = shiftGuests.Guests.Select(g => g.ToSettings()).ToArray();
        _guests = _guestSettings.Select(s => new RegularClient(s)).ToArray();
        _guestNames = shiftGuests.Guests.Select(g => g.Name).ToArray();
        _tableBetSettings = shiftGuests.TableBets;

        var luckCfg = Read<LuckConfig>("clients/config/luck.json");
        _luck = new LuckState(luckCfg, guestCount: _guests.Length);
        if (dealerLuck is int dl && guestLuck is int gl)
            _luck.ApplyModifier(dl - _luck.DealerLuck, gl - _luck.ClientLuck, "Відновлено удачу зі збереження.");

        _risk = _riskBalance!.StartShift(Read<RiskSettings>("risk/config/first-shift.json"), shiftIndex: _shiftIndex);
        _recovery = new RiskRecoveryTracker(_riskBalance.Recovery);
        _report = null;
        _peekedBottom = null;
        _swapRepetitions = 0;
        _cause = "";
        _roundLog = "";
        _lastBjPayouts = null;
        _lastRouletteResult = null;
        _activeGame = _playlist[Math.Min(_completedRounds, _playlist.Length - 1)];
        ClearCards();
    }

    private void StartNextRound()
    {
        _activeGame = _playlist[Math.Min(_completedRounds, _playlist.Length - 1)];
        _roundActive = true;
        _roundSettled = false;
        _exposedThisRound = false;
        _luckGameUsedThisRound = false;
        _peekedBottom = null;
        _cause = "";
        _roundLog = "";
        _lastBjPayouts = null;
        _lastRouletteResult = null;
        _magnetHeld = false;
        _diceHeld = false;
        ClearCards();

        SfxRequested?.Invoke("chips");

        switch (_activeGame)
        {
            case CasinoGameType.Blackjack:
                _bjRound = new BlackjackRound(_rng, _guests.Length);
                for (int seat = 0; seat < _guests.Length; seat++)
                    _bjRound.PlaceBet(seat, _guests[seat].ChooseStake(_bets));
                _bjRound.CloseBets();
                break;

            case CasinoGameType.Roulette:
                _roulette = new RouletteGame(_rng, bank: 5000) { Luck = _luck };
                _rouletteSeatBets = new();
                for (int seat = 0; seat < _guests.Length; seat++)
                {
                    RouletteBet bet = GuestTableBets.ChooseRouletteBet(_guestSettings[seat], _tableBetSettings!, _bets);
                    _roulette.AddBet(bet.Type, bet.Stake, bet.Number);
                    _rouletteSeatBets.Add((seat, bet));
                }
                _selectedPocketIndex = 0;
                _wheelManip = new WheelManipulation(_wheelRules!, WheelTool.Magnet, _selectedPocketIndex, radius: 2, assisted: ExtendedTiming);
                _wheelView.ResetSpin();
                _wheelView.ConfigurePlanning(_selectedPocketIndex, 1f, 0f, _paused);
                break;

            case CasinoGameType.Dice:
                _diceSeatBets = new();
                for (int seat = 0; seat < _guests.Length; seat++)
                {
                    GuestDiceBet bet = GuestTableBets.ChooseDiceBet(_guestSettings[seat], _tableBetSettings!, _bets);
                    _diceSeatBets.Add((seat, bet));
                }
                _selectedRim = 0;
                _dieOrientation = DieOrientation.Standard;
                _diceThrow = new DiceThrowControl(_diceInputRules!, _selectedRim, assisted: ExtendedTiming);
                _diceActor.SetAimState(_dieOrientation.Top, 0f, (float)_diceThrow.IdealPower, _paused);
                break;
        }
    }

    private void StepBlackjack()
    {
        if (_bjRound is null)
            return;

        switch (_bjRound.Phase)
        {
            case RoundPhase.BetsClosed:
                _bjRound.DealInitialCards();
                _handActor.PlayDeal(new Vector2(640, 340));
                SfxRequested?.Invoke("card");
                break;
            case RoundPhase.ClientTurns:
                var snapshot = _bjRound.Snapshot();
                int seat = snapshot.ActiveSeat!.Value;
                _bjRound.Act(seat, _guests[seat].Decide(snapshot.Seats[seat], snapshot.DealerCards[0]));
                _handActor.PlayDeal(new Vector2(SeatX(seat), 340));
                SfxRequested?.Invoke("card");
                break;
            case RoundPhase.DealerTurn:
                _bjRound.StepDealer();
                _handActor.PlayDeal(new Vector2(640, 490));
                SfxRequested?.Invoke("card");
                break;
            case RoundPhase.Settlements:
                _lastBjPayouts = _bjRound.Settle();
                decimal profit = _lastBjPayouts.Sum(p => p.CasinoProfit);
                CompleteRound(profit, string.Join(" · ", _lastBjPayouts.Select(p =>
                    $"{GuestLabel(p.Seat)}: +{p.Returned:0.##}")));
                break;
        }
    }

    private void SettleRoulette()
    {
        if (_roulette is null || _wheelManip is null || _wheelPlanner is null)
            return;

        WheelGestureResult gesture = _wheelManip.Finish();
        int centerPocket = RouletteGame.Wheel[_selectedPocketIndex];
        if (gesture.Strength > 0)
        {
            RouletteInfluencePreview preview = _wheelPlanner.Preview(_roulette.Bets, centerPocket, radius: 2, strength: gesture.Strength);
            if (preview.Legal)
            {
                int steered = _wheelPlanner.PickWeightedPocket(preview, _rng);
                _roulette.SteerNextSpin(steered);
                _luck?.RecordDealerMinigame(success: !gesture.Exposed);
            }
        }
        if (gesture.Exposed)
        {
            _exposedThisRound = true;
            AddCause(TrickRiskBridge.ApplyTrickExposure(_risk!, "magnet-overheat", $"mag-{_shiftIndex}-{_completedRounds}"));
            SfxRequested?.Invoke("warning");
        }

        _lastRouletteResult = _roulette.Spin();
        _wheelView.SpinToResult(_lastRouletteResult.Number);
        decimal houseProfit = _lastRouletteResult.Staked - _lastRouletteResult.Returned;
        string color = _lastRouletteResult.Number == 0 ? "Зелене" : RouletteGame.IsRed(_lastRouletteResult.Number) ? "Червоне" : "Чорне";
        CompleteRound(houseProfit, $"Випало {_lastRouletteResult.Number} ({color}) · Ставки {_lastRouletteResult.Staked}, виплати {_lastRouletteResult.Returned}");
    }

    private void SettleDice()
    {
        if (_diceThrow is null || _dicePlanner is null)
            return;

        DiceThrowResult gesture = _diceThrow.Release();
        int first, second;
        if (gesture.Thrown && gesture.Quality > 0)
        {
            DiceBouncePreview preview = _dicePlanner.Preview(_dieOrientation, gesture.Quality);
            (first, second) = _dicePlanner.RollPrepared(preview, _rng);
            _luck?.RecordDealerMinigame(success: !gesture.Exposed);
        }
        else
        {
            first = _rng.NextInt(6) + 1;
            second = _rng.NextInt(6) + 1;
        }

        if (gesture.Exposed)
        {
            _exposedThisRound = true;
            AddCause(TrickRiskBridge.ApplyTrickExposure(_risk!, "dice-exposed", $"dice-{_shiftIndex}-{_completedRounds}"));
            SfxRequested?.Invoke("warning");
        }

        _diceActor.PlayRollResult(first, second);
        int sum = first + second;
        bool isDouble = first == second;
        decimal houseProfit = 0m;
        foreach (var (_, bet) in _diceSeatBets)
        {
            decimal returned = bet.DoubleBet
                ? (isDouble ? bet.Stake * 4m : 0m)
                : (sum is 7 or 11 ? bet.Stake * 2m : sum is 2 or 3 or 12 ? 0m : bet.Stake);
            houseProfit += bet.Stake - returned;
        }

        CompleteRound(houseProfit, $"Кидок [{first}] + [{second}] = {sum}" + (isDouble ? " (Дубль!)" : ""));
    }

    private void CompleteRound(decimal houseProfit, string log)
    {
        _roundSettled = true;
        _lastRoundProfit = houseProfit;
        _shiftProfit += houseProfit;
        _completedRounds++;
        _roundLog = log;

        SfxRequested?.Invoke(houseProfit >= 0 ? "payout" : "loss");

        AddCause(RoundRisk.ApplyRoundResult(_risk!, _riskBalance!.Outcome, _completedRounds, houseProfit));
        AddCause(_recovery!.RecordRound(_risk!, _completedRounds, _exposedThisRound));

        if (_completedRounds >= _roundLimit)
        {
            _shiftFinished = true;
            bool metTarget = _shiftProfit >= _profitTarget;
            AddCause(RoundRisk.ApplyShiftEnd(_risk!, _riskBalance.Outcome, metTarget));
            AddCause(_recovery.RecordCleanShift(_risk!, shiftIndex: _shiftIndex, metTarget));
            _ledger.RecordShiftPay(_shiftProfit, metTarget, _economy!);
            if (_luck is not null && _luck.Streak > 0)
            {
                var streakBonus = LuckStreakBonus.Calculate(_luck.Snapshot(), baseTipPerStreak: 2m);
                if (streakBonus.BonusTips > 0)
                    _ledger.RecordTip(streakBonus.BonusTips, _economy!, "Чайові за серію вдалих трюків.");
            }
            _report = _ledger.BuildReport();
        }

        if (PracticeTableMode is null)
            SaveCheckpoint();
    }

    private void SaveCheckpoint()
    {
        int nextShift = _shiftFinished && _shiftIndex + 1 < _progression!.Shifts.Length ? _shiftIndex + 1 : _shiftIndex;
        int rounds = _shiftFinished && nextShift != _shiftIndex ? 0 : _completedRounds;
        decimal profit = _shiftFinished && nextShift != _shiftIndex ? 0m : _shiftProfit;
        CheckpointSaved?.Invoke(new ShiftCheckpoint(
            nextShift, Seed, rounds, profit, _ledger.Balance,
            _luck?.DealerLuck ?? 50, _luck?.ClientLuck ?? 50, _risk?.Boss ?? 0, _risk?.Crowd ?? 0));
    }

    private void PeekBottom()
    {
        if (_paused || _bjRound is null)
            return;
        _peekedBottom = _bjRound.PeekBottomCard();
        _handActor.PlayPeek();
        SfxRequested?.Invoke("card");
        Render();
    }

    private void MoveBottomToTop()
    {
        if (_paused || _bjRound is null || _bjRound.Phase is not (RoundPhase.BetsClosed or RoundPhase.ClientTurns))
            return;
        _bjRound.MoveBottomCardToTop();
        _peekedBottom = _bjRound.PeekBottomCard();
        _handActor.PlaySwap();
        SfxRequested?.Invoke("deck");
        Render();
    }

    private void AttemptSwap()
    {
        if (_paused || _bjRound is not { Phase: RoundPhase.ClientTurns } || _timing is null)
            return;
        var snapshot = _bjRound.Snapshot();
        int seat = snapshot.ActiveSeat!.Value;
        QuietWindow window = _timing.WindowFor(_swapRepetitions++, extended: ExtendedTiming, gloves: false);
        _handActor.PlaySwap();
        if (window.Contains(_swapCursor))
        {
            _bjRound.ActWithBottomCard(seat);
            _luck?.RecordDealerMinigame(success: true);
            _peekedBottom = null;
            SfxRequested?.Invoke("success");
        }
        else
        {
            _luck?.RecordDealerMinigame(success: false);
            _exposedThisRound = true;
            AddCause(_risk!.Apply("failed-swap", $"swap-{_shiftIndex}-{_completedRounds}-{_swapRepetitions}"));
            SfxRequested?.Invoke("warning");
        }
        Render();
    }

    private void CycleRouletteSector()
    {
        if (_paused || _wheelRules is null)
            return;
        _selectedPocketIndex = (_selectedPocketIndex + 3) % RouletteGame.Wheel.Count;
        _wheelManip = new WheelManipulation(_wheelRules, WheelTool.Magnet, _selectedPocketIndex, radius: 2, assisted: ExtendedTiming);
        _wheelView.ConfigurePlanning(_selectedPocketIndex, 1f, 0f, _paused);
        Render();
    }

    private void CycleDiceRim()
    {
        if (_paused || _diceInputRules is null)
            return;
        _selectedRim = (_selectedRim + 1) % 3;
        _dieOrientation = _dieOrientation.Turn(DieTurn.North);
        _diceThrow = new DiceThrowControl(_diceInputRules, _selectedRim, assisted: ExtendedTiming);
        _diceActor.SetAimState(_dieOrientation.Top, 0f, (float)_diceThrow.IdealPower, _paused);
        Render();
    }

    private void PlaySlotLuck()
    {
        if (_paused || _luck is null || _luckGames is null || _luckGameUsedThisRound)
            return;
        _luckGameUsedThisRound = true;
        SlotSpinOutcome outcome = LuckMinigameEffects.SpinSlotMachine(_luck, LuckTarget.Dealer, _luckGames, _rng);
        _cause = $"Автомат [{outcome.Reel1}|{outcome.Reel2}|{outcome.Reel3}]: {outcome.Luck.LastReason}";
        SfxRequested?.Invoke("chips");
        Render();
    }

    private void PlayCoinLuck()
    {
        if (_paused || _luck is null || _luckGames is null || _luckGameUsedThisRound)
            return;
        _luckGameUsedThisRound = true;
        CoinFlipOutcome outcome = LuckMinigameEffects.FlipCoin(_luck, LuckTarget.Guests, guessHeads: true, _luckGames, _rng, guestSeat: 0);
        _cause = $"Монетка: {outcome.Luck.LastReason}";
        SfxRequested?.Invoke("chips");
        Render();
    }

    private void AddCause(RiskChange? change)
    {
        if (change is { BossDelta: not 0 } or { CrowdDelta: not 0 })
        {
            string formatted = RiskSummary.FormatChange(change);
            _cause = string.IsNullOrEmpty(_cause) ? formatted : $"{_cause} · {formatted}";
        }
    }

    private void ClearCards()
    {
        foreach (CardView view in _cardViews.Values)
            view.QueueFree();
        _cardViews.Clear();
        if (_peekCardView is not null)
        {
            _peekCardView.QueueFree();
            _peekCardView = null;
        }
    }

    private void SyncVisualCards(RoundSnapshot round)
    {
        var keep = new HashSet<string>();
        Vector2 shoe = new(1110, 460);

        for (int s = 0; s < round.Seats.Count; s++)
        {
            SeatSnapshot seat = round.Seats[s];
            float baseX = SeatX(s) - 96;
            for (int c = 0; c < seat.Cards.Count; c++)
            {
                string key = $"g-{s}-{c}";
                keep.Add(key);
                PlaceCard(key, seat.Cards[c], new Vector2(baseX + c * 32, 304), shoe, c * 0.05);
            }
        }

        // Dealer cards centered at y = 466
        int dealerSlots = round.DealerCards.Count + (round.DealerCardHidden ? 1 : 0);
        float dealerBaseX = 640 - (dealerSlots * 46) / 2f - 20;
        for (int c = 0; c < round.DealerCards.Count; c++)
        {
            string key = $"d-{c}";
            keep.Add(key);
            PlaceCard(key, round.DealerCards[c], new Vector2(dealerBaseX + c * 46, 466), shoe, c * 0.06);
        }
        if (round.DealerCardHidden)
        {
            string key = "d-hidden";
            keep.Add(key);
            PlaceCard(key, null, new Vector2(dealerBaseX + round.DealerCards.Count * 46, 466), shoe, 0.12);
        }

        foreach (string stale in _cardViews.Keys.Where(k => !keep.Contains(k)).ToArray())
        {
            _cardViews[stale].QueueFree();
            _cardViews.Remove(stale);
        }

        if (_peekedBottom is not null)
        {
            if (_peekCardView is null)
            {
                _peekCardView = new CardView(_peekedBottom) { Position = new Vector2(1145, 488), Scale = new Vector2(0.85f, 0.85f) };
                _cardsLayer.AddChild(_peekCardView);
            }
            else
            {
                _peekCardView.SetFace(_peekedBottom);
            }
        }
        else if (_peekCardView is not null)
        {
            _peekCardView.QueueFree();
            _peekCardView = null;
        }
    }

    private void PlaceCard(string key, Card? face, Vector2 target, Vector2 origin, double delay)
    {
        if (!_cardViews.TryGetValue(key, out CardView? view))
        {
            view = new CardView(face);
            _cardsLayer.AddChild(view);
            _cardViews[key] = view;
            view.Place(target, appear: true, paused: _paused, origin: origin, delay: delay);
        }
        else
        {
            bool flipped = view.SetFace(face);
            view.Place(target, appear: flipped, paused: _paused, origin: view.Position, delay: 0, flip: flipped);
        }
    }

    private float SeatX(int seat) => _guests.Length == 2 ? (seat == 0 ? 340f : 940f) : (240f + seat * 400f);

    private void Render()
    {
        string tableName = ShiftGamePlaylist.DisplayName(_activeGame);
        bool metTarget = _shiftProfit >= _profitTarget;
        int totalShifts = _progression?.Shifts.Length ?? 3;

        _heading.Text = _paused
            ? "Пауза · таймери та анімації зупинено"
            : !_shiftStarted
                ? "The House Always Wins"
                : _shiftFinished
                    ? (metTarget ? $"Зміна {_shiftIndex + 1}/{totalShifts} ({_shiftName}) — План виконано!" : $"Зміна {_shiftIndex + 1}/{totalShifts} ({_shiftName}) — План не виконано")
                    : $"Зміна {_shiftIndex + 1}/{totalShifts} · {_shiftName} · Стіл: {tableName}";

        if (_shiftStarted && _risk is not null && _luck is not null)
        {
            _statsLabel.Text = $"Раунди {_completedRounds}/{_roundLimit}  |  Прибуток {_shiftProfit:0.##}/{_profitTarget:0.##}  |  Гаманець {_ledger.Balance:0.##}  |  Удача круп'є {_luck.DealerLuck}/100 (x{_luck.Multiplier})";
            _bossBar.Value = _risk.Boss;
            _crowdBar.Value = _risk.Crowd;
            string alert = RiskAlertEvaluator.Evaluate(_risk, _alerts!).StatusText;
            _bossLabel.Text = $"Гнів боса: {_risk.Boss}/{_risk.Maximum}";
            _crowdLabel.Text = $"Підозра: {_risk.Crowd}/{_risk.Maximum} ({alert})";

            int mood = _exposedThisRound || _risk.Crowd >= 65 ? 2 : _risk.Crowd >= 30 ? 1 : 0;
            RoundSnapshot? bjSnap = _activeGame == CasinoGameType.Blackjack && _roundActive ? _bjRound?.Snapshot() : null;

            for (int seat = 0; seat < 3; seat++)
            {
                bool present = seat < _guests.Length;
                _portraits[seat].Visible = present;
                _seatPlates[seat].Visible = present;
                _chipStacks[seat].Visible = present;
                if (!present)
                    continue;

                float x = SeatX(seat);
                _portraits[seat].Position = new Vector2(x, 158);
                _portraits[seat].SetMood(mood);
                _seatPlates[seat].Position = new Vector2(x - 155, 232);
                _seatPlates[seat].Size = new Vector2(310, 40);
                _chipStacks[seat].Position = new Vector2(x + 122, 336);

                bool activeSeat = bjSnap?.ActiveSeat == seat;
                var plateStyle = NoirTheme.PanelStyle(new Color(activeSeat ? "261e12f0" : "12101ae8"), 0);
                plateStyle.BorderColor = activeSeat ? new Color("f4c553") : new Color("6b5630cc");
                plateStyle.BorderWidthBottom = activeSeat ? 3 : 1;
                _seatPlates[seat].AddThemeStyleboxOverride("panel", plateStyle);

                int guestLuck = seat < _luck.GuestLuck.Count ? _luck.GuestLuck[seat] : 50;
                string extra = "";
                int chips = 0;
                if (bjSnap is not null && seat < bjSnap.Seats.Count)
                {
                    SeatSnapshot s = bjSnap.Seats[seat];
                    chips = Math.Clamp((int)(s.Stake / 3m), 1, 10);
                    extra = s.Cards.Count > 0 ? $" · {s.Total} очок" : $" · Ставка {s.Stake:0.##}";
                }
                else if (_activeGame == CasinoGameType.Roulette && seat < _rouletteSeatBets.Count && _roundActive)
                {
                    var bet = _rouletteSeatBets[seat].Bet;
                    chips = Math.Clamp(bet.Stake / 3, 1, 10);
                    extra = $" · {FormatRouletteBet(bet)}";
                }
                else if (_activeGame == CasinoGameType.Dice && seat < _diceSeatBets.Count && _roundActive)
                {
                    var bet = _diceSeatBets[seat].Bet;
                    chips = Math.Clamp(bet.Stake / 3, 1, 10);
                    extra = $" · {(bet.DoubleBet ? "Дубль" : "Прохід")} {bet.Stake}";
                }

                _chipStacks[seat].SetCount(chips);
                _seatLabels[seat].Text = $"{GuestLabel(seat)} · Удача {guestLuck}/100{extra}";
            }

            // Center visual mode
            bool showBj = _roundActive && _activeGame == CasinoGameType.Blackjack && bjSnap is not null;
            bool showWheel = _roundActive && _activeGame == CasinoGameType.Roulette;
            bool showDice = _roundActive && _activeGame == CasinoGameType.Dice;

            _wheelView.Visible = showWheel;
            _diceActor.Visible = showDice;
            _cardsLayer.Visible = showBj;
            _dealerBadgePanel.Visible = showBj;
            _swapGaugeBar.Visible = showBj && bjSnap!.Phase == RoundPhase.ClientTurns;

            if (showBj)
            {
                SyncVisualCards(bjSnap!);
                _dealerTotalBadge.Text = bjSnap!.DealerTotal is int dt ? $"Рука дилера: {dt}" : (bjSnap.DealerCards.Count > 0 ? "Рука дилера (1 карта прихована)" : "Ставки прийнято — роздайте карти");
                if (_timing is not null && _swapGaugeBar.Visible)
                {
                    QuietWindow qw = _timing.WindowFor(_swapRepetitions, extended: ExtendedTiming, gloves: false);
                    _swapQuietRect.Position = new Vector2((float)(qw.Start * 400.0), 0);
                    _swapQuietRect.Size = new Vector2((float)((qw.End - qw.Start) * 400.0), 16);
                }
            }

            _briefingPanel.Visible = !_roundActive || _shiftFinished;
            if (_shiftFinished && _report is not null)
                _briefingBanner.Text = $"Підсумок зміни «{_shiftName}»\nПрибуток казино: {_shiftProfit:0.##} / {_profitTarget:0.##}\nЗароблено круп'є: +{_report.Earned:0.##} (баланс {_report.ClosingWallet:0.##})";
            else if (!_roundActive)
                _briefingBanner.Text = $"Брифінг зміни «{_shiftName}»\nЦіль прибутку: {_profitTarget:0.##} · Раундів: {_roundLimit}\nПерший стіл: {tableName}";

            string profitStr = string.IsNullOrEmpty(_roundLog) ? "" : $" | Прибуток: {_lastRoundProfit:+0.##;-0.##;0}";
            _toastLabel.Text = string.IsNullOrEmpty(_roundLog) && string.IsNullOrEmpty(_cause)
                ? "Натисніть Space або кнопку дії внизу."
                : $"{_roundLog}{profitStr}" + (string.IsNullOrEmpty(_cause) ? "" : $"  —  {_cause}");
        }

        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool activeUnsettled = _shiftStarted && !_shiftFinished && _roundActive && !_roundSettled;
        bool isBj = activeUnsettled && _activeGame == CasinoGameType.Blackjack && _bjRound is not null;
        bool isRoulette = activeUnsettled && _activeGame == CasinoGameType.Roulette;
        bool isDice = activeUnsettled && _activeGame == CasinoGameType.Dice;

        _advance.Text = !_shiftStarted
            ? "Почати зміну"
            : _shiftFinished
                ? (PracticeTableMode is null && _shiftIndex + 1 < _progression!.Shifts.Length ? $"Наступна зміна ({_shiftIndex + 2}/{_progression.Shifts.Length})" : "Завершити і в меню")
                : !_roundActive || _roundSettled
                    ? $"Наступний раунд · {ShiftGamePlaylist.DisplayName(_playlist[Math.Min(_completedRounds, _playlist.Length - 1)])}"
                    : _activeGame switch
                    {
                        CasinoGameType.Blackjack => _bjRound!.Phase switch
                        {
                            RoundPhase.BetsClosed => "Роздати карти",
                            RoundPhase.ClientTurns => $"Хід: {GuestLabel(_bjRound.Snapshot().ActiveSeat!.Value)}",
                            RoundPhase.DealerTurn => "Хід дилера",
                            RoundPhase.Settlements => "Підбити підсумок",
                            _ => "Далі"
                        },
                        CasinoGameType.Roulette => "Крутити колесо",
                        CasinoGameType.Dice => "Кинути кості",
                        _ => "Далі"
                    };

        _advance.Disabled = _paused;
        _peek.Visible = isBj && _bjRound!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _peek.Disabled = _paused;
        _swap.Visible = isBj && _bjRound!.Phase == RoundPhase.ClientTurns;
        _swap.Disabled = _paused;
        _reorderBtn.Visible = isBj && _bjRound!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _reorderBtn.Disabled = _paused;

        _sectorBtn.Visible = isRoulette;
        _sectorBtn.Disabled = _paused;
        _sectorBtn.Text = $"Сектор: {RouletteGame.Wheel[_selectedPocketIndex]}";
        _magnetBtn.Visible = isRoulette;
        _magnetBtn.Disabled = _paused;

        _rimBtn.Visible = isDice;
        _rimBtn.Disabled = _paused;
        _rimBtn.Text = $"Бортик {_selectedRim + 1} · Грань {_dieOrientation.Top}";
        _diceHoldBtn.Visible = isDice;
        _diceHoldBtn.Disabled = _paused;

        bool canLuckGame = _shiftStarted && !_shiftFinished && !_luckGameUsedThisRound && (!_roundActive || _roundSettled);
        _slotBtn.Visible = canLuckGame;
        _slotBtn.Disabled = _paused;
        _coinBtn.Visible = canLuckGame;
        _coinBtn.Disabled = _paused;

        _pause.Visible = _shiftStarted && !_shiftFinished;
        _pause.Text = _paused ? "Продовжити" : "Пауза";
        _menuBtn.Visible = true;
    }

    private string GuestLabel(int seat) =>
        seat >= 0 && seat < _guestNames.Length ? _guestNames[seat] : $"Гість {seat + 1}";

    private static string FormatRouletteBet(RouletteBet bet) => bet.Type switch
    {
        RouletteBetType.Number => $"Число {bet.Number} ({bet.Stake})",
        RouletteBetType.Red => $"Червоне ({bet.Stake})",
        RouletteBetType.Black => $"Чорне ({bet.Stake})",
        RouletteBetType.Odd => $"Непарне ({bet.Stake})",
        RouletteBetType.Even => $"Парне ({bet.Stake})",
        RouletteBetType.FirstDozen => $"1-ша дюжина ({bet.Stake})",
        RouletteBetType.SecondDozen => $"2-га дюжина ({bet.Stake})",
        RouletteBetType.ThirdDozen => $"3-тя дюжина ({bet.Stake})",
        _ => $"{bet.Type} ({bet.Stake})"
    };

    private static T Read<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString($"res://src/{path}"), JsonOpts)
        ?? throw new InvalidOperationException($"Empty configuration: {path}");
}
