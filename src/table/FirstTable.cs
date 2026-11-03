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
    private static readonly Vector2 DeckPosition = new(128, 480);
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

    // Visual stage nodes
    private Control _stage = null!;
    private GuestPortraitActor[] _portraits = new GuestPortraitActor[3];
    private Panel[] _seatPlates = new Panel[3];
    private Label[] _seatLabels = new Label[3];
    private ChipStackActor[] _chipStacks = new ChipStackActor[3];
    private Control _cardsLayer = null!;
    private CardView _deck = null!;
    private Label _deckLabel = null!;
    private readonly Dictionary<string, CardView> _cardViews = new();
    private CardView? _peekCardView;
    private Panel _dealerBadgePanel = null!;
    private Label _dealerTotalBadge = null!;
    private ShiftOverview _briefingPanel = null!;
    private RouletteWheelView _wheelView = null!;
    private DiceTableActor _diceActor = null!;
    private DealerHandActor _handActor = null!;

    // HUD & controls
    private Label _heading = null!;
    private TableHud _tableHud = null!;
    private RiskGauge _bossGauge = null!;
    private RiskGauge _crowdGauge = null!;
    private Panel _noticePanel = null!;
    private Label _toastLabel = null!;
    private Button _resultDetails = null!;
    private AcceptDialog _detailsDialog = null!;
    private AcceptDialog _diceRulesDialog = null!;
    private Button _diceRulesButton = null!;
    private HBoxContainer _trickBar = null!;
    private Button _advance = null!;
    private Texture2D? _diceActionIcon;
    private Texture2D? _pauseIcon;
    private Texture2D? _resumeIcon;
    private Button _peek = null!;
    private Button _swap = null!;
    private Button _pause = null!;
    private Button _reorderBtn = null!;
    private Button _magnetBtn = null!;
    private Button _recommendedSectorButton = null!;
    private Button _diceHoldBtn = null!;
    private readonly Button[] _rimButtons = new Button[DiceRimNames.Length];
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
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        BuildVisualStage();
        EnsureConfigsLoaded();
        Render();
        _advance.GrabFocus();
    }

    private void BuildVisualStage()
    {
        // Keep the artwork edge to edge while centering the playable table.

        var bg = new TextureRect
        {
            Texture = NoirTheme.LoadTexture("res://assets/art/reference/table-noir-v1.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);
        _stage = new Control { ClipContents = true, CustomMinimumSize = new Vector2(1280, 800),
            MouseFilter = MouseFilterEnum.Ignore };
        center.AddChild(_stage);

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
            lbl.AddThemeFontSizeOverride("font_size", 16);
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

        _deck = new CardView(null) { Position = DeckPosition, Rotation = -0.10f, Visible = false };
        _cardsLayer.AddChild(_deck);
        _deckLabel = NoirTheme.Body("Колода", 16, NoirTheme.Cream);
        _deckLabel.Position = DeckPosition + new Vector2(5, 110);
        _deckLabel.Size = new Vector2(82, 24);
        _deckLabel.Visible = false;
        _stage.AddChild(_deckLabel);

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
        _dealerTotalBadge.AddThemeFontSizeOverride("font_size", 16);
        _dealerTotalBadge.AddThemeColorOverride("font_color", NoirTheme.Gold);
        _dealerBadgePanel.AddChild(_dealerTotalBadge);
        _stage.AddChild(_dealerBadgePanel);

        // 4. Roulette Wheel & Dice Actors (centered on felt)
        _wheelView = new RouletteWheelView
        {
            Position = new Vector2(640, 454), Scale = new Vector2(0.96f, 0.96f),
            Visible = false, ShowInputTip = ShowGuidance
        };
        _stage.AddChild(_wheelView);
        _wheelView.PocketSelected += SelectRouletteSector;
        BuildTrickImpact();

        _diceActor = new DiceTableActor { Position = new Vector2(640, 452), Visible = false };
        _stage.AddChild(_diceActor);

        // 5. Briefing / Shift Summary center card
        _briefingPanel = new ShiftOverview
        {
            Position = new Vector2(310, 339),
            CustomMinimumSize = new Vector2(660, 0)
        };
        _stage.AddChild(_briefingPanel);

        // 6. Dealer animated hands foreground
        _handActor = new DealerHandActor();
        _stage.AddChild(_handActor);

        // 7. Shift information and risk
        _heading = NoirTheme.Heading("The House Always Wins", 24);
        _heading.Position = new Vector2(24, 10);
        _heading.Size = new Vector2(740, 32);
        _stage.AddChild(_heading);

        _tableHud = new TableHud { Position = new Vector2(24, 43) };
        _stage.AddChild(_tableHud);

        _bossGauge = new RiskGauge("Гнів боса", crowd: false) { Position = new Vector2(754, 12), Size = new Vector2(230, 66) };
        _crowdGauge = new RiskGauge("Підозра гостей", crowd: true) { Position = new Vector2(1010, 12), Size = new Vector2(242, 66) };
        _stage.AddChild(_bossGauge);
        _stage.AddChild(_crowdGauge);

        // 8. Consequence Toast / Round Result Strip
        var toastPanel = new Panel { Name = "TableNotice", Position = new Vector2(28, 622), Size = new Vector2(1224, 42), MouseFilter = MouseFilterEnum.Ignore };
        toastPanel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101ae0"), 0, new Color("554629aa")));
        _toastLabel = new Label
        {
            Position = new Vector2(12, 2),
            Size = new Vector2(1200, 38),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _toastLabel.AddThemeFontSizeOverride("font_size", 16);
        _toastLabel.AddThemeColorOverride("font_color", NoirTheme.Gold);
        toastPanel.AddChild(_toastLabel);
        _resultDetails = NoirTheme.StyleSecondary(new Button { Text = "Деталі", Position = new Vector2(1090, 2),
            Size = new Vector2(122, 38), Visible = false }, 16);
        _detailsDialog = CreateHelpDialog("Підсумок раунду");
        _resultDetails.Pressed += () => _detailsDialog.PopupCentered(new Vector2I(620, 240));
        toastPanel.AddChild(_resultDetails);
        _noticePanel = toastPanel;
        _stage.AddChild(_noticePanel);
        BuildTableHelp();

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

        _advance = NoirTheme.StylePrimary(new Button { Text = "Почати зміну", CustomMinimumSize = new Vector2(0, 48), SizeFlagsHorizontal = SizeFlags.ExpandFill }, 20);
        _peek = NoirTheme.StyleSecondary(new Button { Text = "Підглянути", CustomMinimumSize = new Vector2(138, 48) }, 16);
        _swap = NoirTheme.StyleAccent(new Button { Text = "Підміна", CustomMinimumSize = new Vector2(128, 48) }, 16);
        _pause = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(118, 48) }, 16);
        actions.AddChild(_advance);
        actions.AddChild(_peek);
        actions.AddChild(_swap);
        actions.AddChild(_pause);

        _reorderBtn = AddTrickButton("Перекласти нагору", MoveBottomToTop, accent: false);
        _recommendedSectorButton = AddTrickButton("", () => SelectRouletteSector(_recommendedPocketIndex));
        _recommendedSectorButton.TooltipText = "Повернутися до сектора з найменшими виплатами за поточними ставками гостей.";
        _magnetBtn = AddTrickButton("Підготувати магніт", PrepareMagnet, accent: true);
        _magnetBtn.ButtonDown += () => { if (!_paused && _magnetQualified) _magnetHeld = true; };
        _magnetBtn.ButtonUp += () => { _magnetHeld = false; Render(); };

        var rimGroup = new ButtonGroup();
        for (int rim = 0; rim < _rimButtons.Length; rim++)
        {
            int index = rim;
            string name = DiceRimNames[rim];
            var button = AddTrickButton($"{char.ToUpperInvariant(name[0])}{name[1..]} · {DiceRimFaces[rim].Top}",
                () => SelectDiceRim(index));
            button.ToggleMode = true;
            button.ButtonGroup = rimGroup;
            if (ShowGuidance)
                button.TooltipText = $"Бортик підсилює грань {DiceRimFaces[rim].Top} першого кубика.";
            _rimButtons[rim] = button;
        }
        _diceHoldBtn = AddTrickButton("Підготувати відскок", PrepareDice, accent: true);
        _diceHoldBtn.ButtonDown += () =>
        {
            if (!_paused && _diceQualified)
            {
                _diceHeld = true;
                ShowDicePlanning();
            }
        };
        _diceHoldBtn.ButtonUp += ReleaseDice;
        _diceRulesDialog = CreateHelpDialog("Ставки в костях");
        _diceRulesDialog.DialogText = "Суть гри: гості ставлять на результат кидка двох кубиків. Ви граєте за казино — ваша мета, щоб ставки гостей програли й залишилися в касі.\n\n" +
            "Прохід · сума 7 або 11: гість отримує виплату ×2. Сума 2, 3 або 12: казино забирає ставку. Інша сума (4–6, 8–10): повернення ставки.\n\n" +
            "Дубль · однакові грані (1+1 … 6+6): виплата ×4. Різні грані: казино забирає ставку.\n\n" +
            "Навіщо бортик і відскок: звичайний кидок випадковий. Підготовлений відскок підсилює грань першого кубика (Лівий → 1, Дальній → 5, Правий → 6), другий кубик лишається випадковим. " +
            "Проти «Проходу» найвигідніший лівий бортик (грань 1 дає суми 2 і 3). Якщо всі поставили на «Дубль», бортик не допомагає — кидайте без трюку.";
        _diceRulesButton = AddTrickButton("Правила ставок",
            () => _diceRulesDialog.PopupCentered(new Vector2I(640, 320)));

        _slotBtn = AddTrickButton("Автомат удачі", () => OpenOptionalLuck("slot"));
        _slotBtn.TooltipText = "Зіграти в автомат, щоб змінити удачу круп'є.";
        _coinBtn = AddTrickButton("Монетка удачі", () => OpenOptionalLuck("coin"));
        _coinBtn.TooltipText = "Підкинути монетку, щоб вплинути на удачу обраного гостя.";
        _exerciseButton = AddTrickButton("", OpenRoundExercise);
        _exerciseButton.TooltipText = "Тренування між раундами. Результат не змінює вашу кампанію.";
        BuildLuckHelp();
        _menuBtn = AddTrickButton(PracticeTableMode is null ? "До меню" : "До каталогу",
            () => ExitToMenuRequested?.Invoke(), accent: false);
        TableIcons.Set(_slotBtn, TableIcon.Slot, NoirTheme.Gold);
        TableIcons.Set(_coinBtn, TableIcon.Coin, NoirTheme.Gold);
        TableIcons.Set(_menuBtn, TableIcon.Exit, NoirTheme.Muted);
        TableIcons.Set(_diceHoldBtn, TableIcon.Power, NoirTheme.Cream);
        TableIcons.Set(_reorderBtn, TableIcon.Reorder, NoirTheme.Cream);
        TableIcons.Set(_peek, TableIcon.Peek, NoirTheme.Cream);
        TableIcons.Set(_swap, TableIcon.Swap, NoirTheme.Cream);
        TableIcons.Set(_magnetBtn, TableIcon.Magnet, NoirTheme.Cream);
        TableIcons.Set(_pause, TableIcon.Pause, NoirTheme.Cream);
        _pauseIcon = _pause.Icon;
        _resumeIcon = TableIcons.Texture(TableIcon.Play);
        TableIcons.Set(_advance, TableIcon.Dice, NoirTheme.InkDark);
        _diceActionIcon = _advance.Icon;

        _advance.Pressed += Advance;
        _peek.Pressed += PeekBottom;
        _swap.Pressed += AttemptSwap;
        _pause.Pressed += TogglePause;
    }

    private AcceptDialog CreateHelpDialog(string title)
    {
        var dialog = new AcceptDialog { Title = title, OkButtonText = "Закрити", Exclusive = true };
        AddChild(dialog);
        dialog.GetLabel().AutowrapMode = TextServer.AutowrapMode.WordSmart;
        dialog.GetLabel().AddThemeFontSizeOverride("font_size", 18);
        return dialog;
    }

    private Button AddTrickButton(string text, Action? callback, bool accent = false)
    {
        var btn = new Button { Text = text, CustomMinimumSize = new Vector2(0, 38) };
        if (accent)
            NoirTheme.StyleAccent(btn, 16);
        else
            NoirTheme.StyleSecondary(btn, 16);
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
        StartTrickPool();
        Render();
    }

    public void RestoreCheckpoint(ShiftCheckpoint checkpoint)
    {
        EnsureConfigsLoaded();
        Seed = checkpoint.Seed;
        _ledger = new DealerLedger(checkpoint.DealerBalance);
        BeginShift(checkpoint.ShiftIndex, checkpoint.CasinoProfit, checkpoint.CompletedRounds,
            checkpoint.DealerLuck, checkpoint.ClientLuck, checkpoint.BossAnger, checkpoint.CrowdSuspicion,
            applyStartRelief: checkpoint.StartsNewShift ?? checkpoint.CompletedRounds == 0);
        _luckGameUsedThisRound = true;
        StartTrickPool();
        Render();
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

    private void EnsureConfigsLoaded()
    {
        if (_progression is not null)
            return;
        _progression = Read<ShiftProgressionConfig>("core/config/shifts.json");
        _roster = Read<ShiftGuestRoster>("clients/config/shift-guests.json");
        _economy = Read<EconomySettings>("core/config/economy.json");
        _luckGames = Read<LuckGamesSettings>("clients/config/luck-games.json");
        LoadRoundLuckRules();
        _riskBalance = Read<ShiftRiskBalance>("risk/config/shift-balance.json");
        _alerts = Read<RiskAlertThresholds>("risk/config/alerts.json");
        _wheelRules = Read<WheelInputRules>("table/config/wheel-manipulation.json");
        _wheelPlanner = new RouletteInfluencePlanner(Read<RouletteInfluenceRules>("core/config/roulette-influence.json"));
        _diceRules = Read<DiceInfluenceRules>("core/config/dice-influence.json");
        _dicePlanner = new DiceBouncePlanner(_diceRules);
        _diceInputRules = Read<DiceInputRules>("table/config/dice-throw.json");
    }

    private void BeginShift(int shiftIndex, decimal startingProfit, int completedRounds,
        int? dealerLuck, int? guestLuck, int bossAnger, int crowdSuspicion, bool applyStartRelief = true)
    {
        _shiftIndex = Math.Clamp(shiftIndex, 0, _progression!.Shifts.Length - 1);
        ShiftSettings settings = _progression.ForShift(_shiftIndex);
        ShiftGuests shiftGuests = _roster!.ForShift(_shiftIndex);

        _shiftName = IsTraining ? "Навчання" : shiftGuests.Name;
        _roundLimit = PracticeTableMode is not null ? 3 : settings.RoundLimit;
        _profitTarget = settings.ProfitTarget;
        _completedRounds = Math.Clamp(completedRounds, 0, _roundLimit);
        _shiftProfit = startingProfit;
        _shiftFinished = _completedRounds >= _roundLimit;
        _shiftStarted = true;
        _roundActive = false;
        _roundSettled = false;
        _luckGameUsedThisRound = false;

        _rng = new SeededRandom(Seed + _shiftIndex * 101);
        _bets = new SeededRandom(~(Seed + _shiftIndex * 101));

        _playlist = PracticeTableMode is CasinoGameType pinned
            ? Enumerable.Repeat(pinned, _roundLimit).ToArray()
            : IsTraining ? CreateTrainingPlaylist(_roundLimit)
            : ShiftGamePlaylist.Generate(_roundLimit, new SeededRandom((Seed + _shiftIndex * 37) ^ 0x5A));

        _exerciseOrder = TableExercise.Shuffle(Seed);
        _guestSettings = shiftGuests.Guests.Select(g => g.ToSettings()).ToArray();
        _guests = _guestSettings.Select(s => new RegularClient(s)).ToArray();
        _guestNames = shiftGuests.Guests.Select(g => g.Name).ToArray();
        _tableBetSettings = shiftGuests.TableBets;

        _luck = new LuckState(TableLuckConfig(), guestCount: _guests.Length);
        if (dealerLuck is int dl && guestLuck is int gl)
            _luck.ApplyModifier(dl - _luck.DealerLuck, gl - _luck.ClientLuck, "Відновлено удачу зі збереження.");
        _lastLuckChange = _luck.Snapshot().LastReason;
        _roundLuckNote = "";

        RiskSettings riskSettings = Read<RiskSettings>("risk/config/first-shift.json");
        _risk = _riskBalance!.StartShift(riskSettings, _shiftIndex, Math.Min(bossAnger, riskSettings.Maximum),
            Math.Min(crowdSuspicion, riskSettings.Maximum), applyStartRelief);
        _recovery = new RiskRecoveryTracker(_riskBalance.Recovery);
        _report = null;
        _peekedBottom = null;
        _cause = "";
        _roundLog = "";
        _lastBjPayouts = null;
        _lastRouletteResult = null;
        _knownTopCard = null;
        _activeGame = _playlist[Math.Min(_completedRounds, _playlist.Length - 1)];
        ClearCards();
    }

    private static CasinoGameType[] CreateTrainingPlaylist(int rounds)
    {
        CasinoGameType[] tables = { CasinoGameType.Blackjack, CasinoGameType.Roulette, CasinoGameType.Dice };
        return Enumerable.Range(0, rounds).Select(index => tables[index % tables.Length]).ToArray();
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
        _magnetQualified = false;
        _diceQualified = false;
        _knownTopCard = null;
        _trickAttempts = 0;
        CaptureRoundLuck();
        ClearCards();

        SfxRequested?.Invoke("chips");

        switch (_activeGame)
        {
            case CasinoGameType.Blackjack:
                _bjRound = PrepareBlackjack();
                break;

            case CasinoGameType.Roulette:
                _roulette = new RouletteGame(_rng, bank: 5000);
                _rouletteSeatBets = new();
                for (int seat = 0; seat < _guests.Length; seat++)
                {
                    RouletteBet bet = GuestTableBets.ChooseRouletteBet(_guestSettings[seat], _tableBetSettings!, _bets);
                    _roulette.AddBet(bet.Type, bet.Stake, bet.Number);
                    _rouletteSeatBets.Add((seat, bet));
                }
                _recommendedPocketIndex = ShowGuidance ? FindRecommendedPocket(_roulette.Bets) : 0;
                _selectedPocketIndex = _recommendedPocketIndex;
                _wheelManip = new WheelManipulation(_wheelRules!, WheelTool.Magnet, _selectedPocketIndex, radius: MagnetRadius, assisted: ExtendedTiming);
                _wheelView.ResetSpin();
                ShowMagnetPlanning();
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
                ShowDicePlanning();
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
                break;
            case RoundPhase.ClientTurns:
                var snapshot = _bjRound.Snapshot();
                int seat = snapshot.ActiveSeat!.Value;
                _bjRound.Act(seat, DecideBlackjack(snapshot.Seats[seat], snapshot.DealerCards[0]));
                break;
            case RoundPhase.DealerTurn:
                _bjRound.StepDealer();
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

        WheelGestureResult? gesture = _magnetQualified ? _wheelManip.Finish() : null;
        int centerPocket = RouletteGame.Wheel[_selectedPocketIndex];
        bool magnetApplied = false;
        if (gesture is { Strength: > 0 })
        {
            RouletteInfluencePreview preview = _wheelPlanner.Preview(_roulette.Bets, centerPocket, radius: MagnetRadius, strength: gesture.Strength);
            if (preview.Legal)
            {
                int steered = _wheelPlanner.PickWeightedPocket(preview, _rng);
                _roulette.SteerNextSpin(steered);
                magnetApplied = true;
                UseTrickResult("Магніт");
                if (!gesture.Exposed)
                    RecordQuietTrick();
            }
        }
        if (gesture is { Exposed: true })
        {
            RecordTrickFailure("magnet-overheat", $"mag-{_shiftIndex}-{_completedRounds}", "Магніт перегрівся.");
            SfxRequested?.Invoke("warning");
        }
        else if (gesture is { Strength: 0, Charge: < 1 })
        {
            RecordTrickFailure("noticed-trick", $"mag-{_shiftIndex}-{_completedRounds}", "Імпульс магніту промахнувся.");
            SfxRequested?.Invoke("warning");
        }

        if (!magnetApplied && _roundLuck.RollsInfluence(_rng))
        {
            int pocket = PickLuckyResult(() => _rng.NextInt(RouletteGame.Wheel.Count),
                number => -_roulette.Bets.Sum(bet => RouletteGame.ReturnFor(bet, number)), "номер на колесі");
            _roulette.SteerNextSpin(pocket);
        }
        _lastRouletteResult = _roulette.Spin();
        _wheelView.SpinToResult(_lastRouletteResult.Number);
        decimal houseProfit = _lastRouletteResult.Staked - _lastRouletteResult.Returned;
        string color = _lastRouletteResult.Number == 0 ? "Зелене" : RouletteGame.IsRed(_lastRouletteResult.Number) ? "Червоне" : "Чорне";
        string outcomes = string.Join("\n", _rouletteSeatBets.Select(entry =>
        {
            int returned = RouletteGame.ReturnFor(entry.Bet, _lastRouletteResult.Number);
            string result = returned > 0 ? $"виплата {returned}" : "втрата ставки";
            return $"{GuestLabel(entry.Seat)} · {FormatRouletteBet(entry.Bet)} · {result}";
        }));
        CompleteRound(houseProfit, $"Випало {_lastRouletteResult.Number} ({color}) · Ставки {_lastRouletteResult.Staked}, виплати {_lastRouletteResult.Returned}\n{outcomes}");
    }

    private void SettleDice(bool useBounce)
    {
        if (_diceThrow is null || _dicePlanner is null)
            return;

        DiceThrowResult? gesture = useBounce && _diceQualified ? _diceThrow.Release() : null;
        int first, second;
        if (gesture is { Thrown: true, Quality: > 0 })
        {
            DiceBouncePreview preview = _dicePlanner.Preview(_dieOrientation, gesture.Quality);
            (first, second) = _dicePlanner.RollPrepared(preview, _rng);
            UseTrickResult("Відскок");
        }
        else
        {
            (first, second) = RollDiceWithLuck();
        }

        if (gesture is { Exposed: true } or { Thrown: false } or { Quality: 0 })
        {
            RecordTrickFailure("dice-exposed", $"dice-{_shiftIndex}-{_completedRounds}", "Керований відскок зірвався.");
            SfxRequested?.Invoke("warning");
        }
        else if (gesture is not null)
            RecordQuietTrick();

        _diceActor.PlayRollResult(first, second);
        int sum = first + second;
        bool isDouble = first == second;
        decimal houseProfit = 0m;
        var outcomes = new List<string>();
        foreach (var (seat, bet) in _diceSeatBets)
        {
            decimal returned = DiceTableOdds.Returned(bet, first, second);
            houseProfit += bet.Stake - returned;
            string result = returned == 0 ? "втрата ставки" : returned == bet.Stake ? "повернення" : $"виплата {returned:0.##}";
            outcomes.Add($"{GuestLabel(seat)}: {result}");
        }

        CompleteRound(houseProfit, $"{first} + {second} = {sum}" + (isDouble ? " · Дубль" : "") + $" · {string.Join(" · ", outcomes)}");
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

        SaveCheckpoint();
    }

    private void SaveCheckpoint()
    {
        if (IsTraining || PracticeTableMode is not null)
            return;

        int nextShift = _shiftFinished && _shiftIndex + 1 < _progression!.Shifts.Length ? _shiftIndex + 1 : _shiftIndex;
        int rounds = _shiftFinished && nextShift != _shiftIndex ? 0 : _completedRounds;
        decimal profit = _shiftFinished && nextShift != _shiftIndex ? 0m : _shiftProfit;
        CheckpointSaved?.Invoke(new ShiftCheckpoint(
            nextShift, Seed, rounds, profit, _ledger.Balance,
            _luck?.DealerLuck ?? 50, _luck?.ClientLuck ?? 50, _risk?.Boss ?? 0, _risk?.Crowd ?? 0,
            StartsNewShift: nextShift != _shiftIndex));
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

    private void ClearCards()
    {
        _handActor.ResetMotion();
        foreach (CardView view in _cardViews.Values)
            view.QueueFree();
        _cardViews.Clear();
        if (_peekCardView is not null)
        {
            _peekCardView.Hide();
            _peekCardView.QueueFree();
            _peekCardView = null;
        }
    }

    private void SyncVisualCards(RoundSnapshot round)
    {
        var keep = new HashSet<string>();
        bool handMoved = false;

        for (int s = 0; s < round.Seats.Count; s++)
        {
            SeatSnapshot seat = round.Seats[s];
            float baseX = SeatX(s) - 96;
            for (int c = 0; c < seat.Cards.Count; c++)
            {
                string key = $"g-{s}-{c}";
                keep.Add(key);
                PlaceCard(key, seat.Cards[c], new Vector2(baseX + c * 37, 304), c * 0.05, ref handMoved);
            }
        }

        // Dealer cards centered at y = 466
        int dealerSlots = round.DealerCards.Count + (round.DealerCardHidden ? 1 : 0);
        float dealerBaseX = 640 - (dealerSlots * 46) / 2f - 20;
        for (int c = 0; c < round.DealerCards.Count; c++)
        {
            string key = $"d-{c}";
            keep.Add(key);
            PlaceCard(key, round.DealerCards[c], new Vector2(dealerBaseX + c * 46, 466), c * 0.06, ref handMoved);
        }
        if (round.DealerCardHidden)
        {
            string key = $"d-{round.DealerCards.Count}";
            keep.Add(key);
            PlaceCard(key, null, new Vector2(dealerBaseX + round.DealerCards.Count * 46, 466), 0.12, ref handMoved);
        }

        foreach (string stale in _cardViews.Keys.Where(k => !keep.Contains(k)).ToArray())
        {
            _cardViews[stale].QueueFree();
            _cardViews.Remove(stale);
        }

        if (_peekedBottom is { } peeked && _bjRound?.IsCardInDeck(peeked) != true)
            _peekedBottom = null;

        if (_peekedBottom is not null)
        {
            if (_peekCardView is null)
            {
                _peekCardView = new CardView(_peekedBottom) { Position = DeckPosition + new Vector2(61, 23), Scale = new Vector2(0.78f, 0.78f) };
                _cardsLayer.AddChild(_peekCardView);
            }
            else
            {
                _peekCardView.SetFace(_peekedBottom);
            }
        }
        else if (_peekCardView is not null)
        {
            _peekCardView.Hide();
            _peekCardView.QueueFree();
            _peekCardView = null;
        }
    }

    private void PlaceCard(string key, Card? face, Vector2 target, double delay, ref bool handMoved)
    {
        if (!_cardViews.TryGetValue(key, out CardView? view))
        {
            view = new CardView(face);
            _cardsLayer.AddChild(view);
            _cardViews[key] = view;
            view.Place(target, appear: true, paused: _paused, origin: DeckPosition, delay: handMoved ? delay : 0);
            if (!handMoved)
            {
                handMoved = true;
                _handActor.PlayDeal(DeckPosition, target);
                _handActor.SetPaused(_paused);
                SfxRequested?.Invoke("card");
            }
        }
        else
        {
            bool flipped = view.SetFace(face);
            view.Place(target, appear: flipped, paused: _paused, origin: view.Position, delay: 0, flip: flipped);
            if (flipped)
                SfxRequested?.Invoke("card");
        }
    }

    private float SeatX(int seat) => _guests.Length == 2 ? (seat == 0 ? 340f : 940f) : (240f + seat * 400f);

    private void Render()
    {
        string tableName = ShiftGamePlaylist.DisplayName(_activeGame);
        int totalShifts = _progression?.Shifts.Length ?? 3;

        _heading.Text = _paused
            ? "Пауза · таймери та анімації зупинено"
            : !_shiftStarted
                ? "The House Always Wins"
                : IsTraining ? (_shiftFinished ? "Навчальну зміну завершено" : $"Навчальна зміна · {tableName}")
                : _shiftFinished ? $"Зміна {_shiftIndex + 1}/{totalShifts} · Підсумок"
                : PracticeTableMode is not null ? $"Проба · {tableName}"
                : $"Зміна {_shiftIndex + 1}/{totalShifts} · {_shiftName} · {tableName}";

        if (_shiftStarted && _risk is not null && _luck is not null)
        {
            _tableHud.ShowValues(_completedRounds, _roundLimit, _shiftProfit, _profitTarget, _ledger.Balance,
                _luck.DealerLuck, _luck.Multiplier, CurrentRoundLuck());
            RiskAlertSnapshot alert = RiskAlertEvaluator.Evaluate(_risk, _alerts!);
            _bossGauge.Update(_risk.Boss, _risk.Maximum, alert.BossLevel);
            _crowdGauge.Update(_risk.Crowd, _risk.Maximum, alert.CrowdLevel);

            int mood = _exposedThisRound || _risk.Crowd >= 65 ? 2 : _risk.Crowd >= 30 ? 1 : 0;
            RoundSnapshot? bjSnap = _activeGame == CasinoGameType.Blackjack && _roundActive ? _bjRound?.Snapshot() : null;
            bool diceBetsVisible = _activeGame == CasinoGameType.Dice && _roundActive;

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
                bool hasRoundInfo = diceBetsVisible || bjSnap is not null ||
                    _activeGame == CasinoGameType.Roulette && _roundActive;
                _seatPlates[seat].Size = new Vector2(310, hasRoundInfo ? 52 : 40);
                _seatLabels[seat].Size = new Vector2(294, hasRoundInfo ? 48 : 36);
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
                    extra = $"\nСтавка {s.Stake:0.##}" + (s.Cards.Count > 0 ? $" · {s.Total} очок" : "");
                }
                else if (_activeGame == CasinoGameType.Roulette && seat < _rouletteSeatBets.Count && _roundActive)
                {
                    var bet = _rouletteSeatBets[seat].Bet;
                    chips = Math.Clamp(bet.Stake / 3, 1, 10);
                    extra = $"\n{FormatRouletteBet(bet)}";
                }
                else if (diceBetsVisible && seat < _diceSeatBets.Count)
                {
                    var bet = _diceSeatBets[seat].Bet;
                    chips = Math.Clamp(bet.Stake / 3, 1, 10);
                    extra = $"\n{(bet.DoubleBet ? "Дубль (пара ×4)" : "Прохід (7, 11 ×2)")} · ставка {bet.Stake}";
                }

                _chipStacks[seat].SetCount(chips);
                _seatLabels[seat].Text = $"{GuestLabel(seat)} · Удача {guestLuck}/100{extra}";
            }

            // Center visual mode
            bool showBj = _roundActive && _activeGame == CasinoGameType.Blackjack && bjSnap is not null;
            bool showWheel = _roundActive && _activeGame == CasinoGameType.Roulette;
            bool showDice = _roundActive && _activeGame == CasinoGameType.Dice;

            _wheelView.Visible = showWheel;
            _trickImpact.Visible = !_roundSettled && !_shiftFinished &&
                (showWheel && (ShowGuidance || _magnetQualified) || showDice && ShowGuidance);
            if (showDice && ShowGuidance && _trickImpact.Visible)
                UpdateDiceImpact();
            _diceActor.Visible = showDice;
            _cardsLayer.Visible = showBj;
            _deck.Visible = _deckLabel.Visible = showBj;
            _dealerBadgePanel.Visible = showBj;

            if (showBj)
            {
                SyncVisualCards(bjSnap!);
                _dealerTotalBadge.Text = bjSnap!.DealerTotal is int dt ? $"Рука дилера: {dt}"
                    : bjSnap.DealerCards.Count > 0 ? "Рука дилера (1 карта прихована)"
                    : ShowGuidance ? "Ставки прийнято. Роздайте карти." : "Ставки прийнято";
            }

            _briefingPanel.Visible = !_roundActive || _shiftFinished;
            if (_shiftFinished && _report is not null)
                _briefingPanel.ShowResult(_shiftName, _shiftProfit, _profitTarget, _report);
            else if (!_roundActive)
                _briefingPanel.ShowBriefing(_shiftName, _profitTarget, _roundLimit, tableName, IsTraining);

            UpdateTableHelp(bjSnap);

            bool showResult = !string.IsNullOrEmpty(_roundLog);
            string profit = $"Прибуток: {_lastRoundProfit:+0.##;-0.##;0}";
            _resultDetails.Visible = showResult;
            _toastLabel.Size = new Vector2(showResult ? 1062 : 1200, 38);
            if (showResult)
            {
                string outcome = showWheel ? _roundLog.Split(" · ", 2)[0] : _roundLog;
                _toastLabel.Text = $"{outcome}   ·   {profit}";
                _detailsDialog.DialogText = $"{_roundLog}\n{profit}\n\n{_roundLuckNote}" +
                    (string.IsNullOrEmpty(_cause) ? "" : $"\n\n{_cause}");
            }
            else
            {
                _toastLabel.Text = !string.IsNullOrEmpty(_cause) ? _cause
                    : !ShowGuidance ? ""
                    : showBj && bjSnap!.Phase is (RoundPhase.BetsClosed or RoundPhase.ClientTurns) ? "Трюк відкриває випадкову вправу."
                    : showDice ? "Можна кинути одразу або підготувати відскок."
                    : showWheel ? "Можна крутити одразу або підготувати магніт."
                    : "Пробіл — дія раунду. Esc — пауза.";
            }
            _noticePanel.Visible = showResult || !string.IsNullOrEmpty(_toastLabel.Text);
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
                ? (HasNextShift ? $"Наступна зміна ({_shiftIndex + 2}/{_progression!.Shifts.Length})" : "Завершити і в меню")
                : IsTraining && !_roundActive && _completedRounds == 0 ? "Почати навчальну зміну"
                : !_roundActive || _roundSettled
                    ? $"Наступний раунд · {ShiftGamePlaylist.DisplayName(_playlist[Math.Min(_completedRounds, _playlist.Length - 1)])}"
                    : _activeGame switch
                    {
                        CasinoGameType.Blackjack => _bjRound!.Phase switch
                        {
                            RoundPhase.BetsClosed => "Роздати карти",
                            RoundPhase.ClientTurns => $"Зіграти хід гостя · {GuestLabel(_bjRound.Snapshot().ActiveSeat!.Value)}",
                            RoundPhase.DealerTurn => "Зіграти хід круп'є",
                            RoundPhase.Settlements => "Підбити підсумок",
                            _ => "Далі"
                        },
                        CasinoGameType.Roulette => "Крутити колесо",
                        CasinoGameType.Dice => "Кинути без трюку",
                        _ => "Далі"
                    };

        _advance.Disabled = _paused;
        _advance.Icon = isDice ? _diceActionIcon : null;
        _peek.Visible = isBj && _bjRound!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _peek.Disabled = _paused;
        _swap.Visible = isBj && _bjRound!.Phase == RoundPhase.ClientTurns;
        _swap.Disabled = _paused;
        _reorderBtn.Visible = isBj && _bjRound!.Phase is RoundPhase.BetsClosed or RoundPhase.ClientTurns;
        _reorderBtn.Disabled = _paused;

        bool choosingSector = isRoulette && !_paused && !_magnetQualified;
        _wheelView.SetSelectionEnabled(choosingSector);
        _recommendedSectorButton.Visible = ShowGuidance && isRoulette && !_magnetQualified;
        _recommendedSectorButton.Disabled = !choosingSector;
        if (_recommendedSectorButton.Visible)
            _recommendedSectorButton.Text = $"До рекомендованого сектора {RouletteGame.Wheel[_recommendedPocketIndex]}";
        _magnetBtn.Visible = isRoulette;
        _magnetBtn.Disabled = _paused;
        _magnetBtn.Text = _magnetQualified ? "Магніт (тримати)" : "Підготувати магніт";

        for (int rim = 0; rim < _rimButtons.Length; rim++)
        {
            _rimButtons[rim].Visible = isDice;
            _rimButtons[rim].Disabled = _paused || _diceQualified;
            _rimButtons[rim].SetPressedNoSignal(rim == _selectedRim);
        }
        _diceRulesButton.Visible = isDice;
        _diceHoldBtn.Visible = isDice;
        _diceHoldBtn.Disabled = _paused;
        _diceHoldBtn.Text = _diceQualified ? "Утримати для відскоку" : "Підготувати відскок";

        bool showLuckGames = _shiftStarted && !_shiftFinished && !_luckGameUsedThisRound && (!_roundActive || _roundSettled);
        _slotBtn.Visible = showLuckGames;
        _slotBtn.Disabled = _paused;
        _coinBtn.Visible = showLuckGames;
        _coinBtn.Disabled = _paused;

        _pause.Visible = _shiftStarted && !_shiftFinished;
        _pause.Icon = _paused ? _resumeIcon : _pauseIcon;
        _pause.Text = _paused ? "Продовжити" : "Пауза";
        _exerciseButton.Visible = PracticeTableMode is null && _shiftStarted && !_shiftFinished &&
            (!_roundActive || _roundSettled);
        _exerciseButton.Disabled = _paused;
        if (_exerciseButton.Visible)
            _exerciseButton.Text = $"Вправа: {RoundExercise.Title}";

        _luckHelpButton.Visible = _shiftStarted;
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
        RouletteBetType.Low => $"1–18 ({bet.Stake})",
        RouletteBetType.High => $"19–36 ({bet.Stake})",
        RouletteBetType.FirstDozen => $"Дюжина 1–12 ({bet.Stake})",
        RouletteBetType.SecondDozen => $"Дюжина 13–24 ({bet.Stake})",
        RouletteBetType.ThirdDozen => $"Дюжина 25–36 ({bet.Stake})",
        _ => $"{bet.Type} ({bet.Stake})"
    };

    private static T Read<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(Godot.FileAccess.GetFileAsString($"res://src/{path}"), JsonOpts)
        ?? throw new InvalidOperationException($"Empty configuration: {path}");
}
