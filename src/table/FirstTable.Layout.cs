using Godot;
using House.Screens;

namespace House.Table;

public partial class FirstTable
{
    private readonly record struct SeatLayout(Vector2 Portrait, Vector2 Plate, Vector2 Chips,
        Vector2 PlateSize, Vector2 LabelSize);

    // Visual stage nodes
    private Control _stage = null!;
    private readonly GuestPortraitActor[] _portraits = new GuestPortraitActor[3];
    private readonly Panel[] _seatPlates = new Panel[3];
    private readonly Label[] _seatLabels = new Label[3];
    private readonly ChipStackActor[] _chipStacks = new ChipStackActor[3];
    private readonly SeatLayout[] _seatLayouts = new SeatLayout[3];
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

    private void BindTableLayout()
    {
        _stage = GetNode<Control>("%Stage");
        for (int seat = 0; seat < _portraits.Length; seat++)
        {
            int number = seat + 1;
            _portraits[seat] = GetNode<GuestPortraitActor>($"%Portrait{number}");
            _seatPlates[seat] = GetNode<Panel>($"%Seat{number}");
            _seatLabels[seat] = _seatPlates[seat].GetNode<Label>("Name");
            _chipStacks[seat] = GetNode<ChipStackActor>($"%Chips{number}");
            _seatLayouts[seat] = new SeatLayout(_portraits[seat].Position, _seatPlates[seat].Position,
                _chipStacks[seat].Position, _seatPlates[seat].Size, _seatLabels[seat].Size);
        }

        _cardsLayer = GetNode<Control>("%Cards");
        _deck = new CardView(null) { Position = DeckPosition, Rotation = -0.10f, Visible = false };
        _cardsLayer.AddChild(_deck);
        _deckLabel = GetNode<Label>("%DeckLabel");
        _dealerBadgePanel = GetNode<Panel>("%DealerBadge");
        _dealerTotalBadge = GetNode<Label>("%DealerTotal");

        _wheelView = GetNode<RouletteWheelView>("%Roulette");
        _wheelView.ShowPracticeTip(ShowGuidance);
        _wheelView.PocketSelected += SelectRouletteSector;
        _diceActor = GetNode<DiceTableActor>("%Dice");
        _briefingPanel = GetNode<ShiftOverview>("%ShiftOverview");
        _handActor = GetNode<DealerHandActor>("%DealerHands");
        BuildTrickImpact();
        _stage.MoveChild(_trickImpact, _diceActor.GetIndex());

        _heading = GetNode<Label>("%Heading");
        _tableHud = GetNode<TableHud>("%TableHud");
        _bossGauge = GetNode<RiskGauge>("%BossRisk");
        _crowdGauge = GetNode<RiskGauge>("%GuestRisk");
        _noticePanel = GetNode<Panel>("%TableNotice");
        _toastLabel = GetNode<Label>("%Message");
        _resultDetails = NoirTheme.StyleSecondary(GetNode<Button>("%Details"), 16);
        _detailsDialog = CreateHelpDialog("Підсумок раунду");
        _resultDetails.Pressed += () => _detailsDialog.PopupCentered(new Vector2I(620, 240));
        BuildTableHelp();
        _stage.MoveChild(_tableHelp, GetNode<Control>("%Dock").GetIndex());

        BindTableButtons();
    }

    private Vector2 SeatOffset(int seat) => _guests.Length == 2
        ? new Vector2(seat == 0 ? 100 : -100, 0)
        : Vector2.Zero;

    private void BindTableButtons()
    {
        _advance = NoirTheme.StylePrimary(GetNode<Button>("%Advance"), 20);
        _peek = NoirTheme.StyleSecondary(GetNode<Button>("%Peek"), 16);
        _swap = NoirTheme.StyleAccent(GetNode<Button>("%Swap"), 16);
        _pause = NoirTheme.StyleSecondary(GetNode<Button>("%Pause"), 16);

        _reorderBtn = BindTrickButton("%Reorder", MoveBottomToTop);
        _recommendedSectorButton = BindTrickButton("%RecommendedSector", () => SelectRouletteSector(_recommendedPocketIndex));
        _recommendedSectorButton.TooltipText = "Повернутися до сектора з найменшими виплатами за поточними ставками гостей.";
        _magnetBtn = BindTrickButton("%Magnet", PrepareMagnet, accent: true);
        _magnetBtn.ButtonDown += () => { if (!_paused && _magnetQualified) _magnetHeld = true; };
        _magnetBtn.ButtonUp += () => { _magnetHeld = false; Render(); };

        var rimGroup = new ButtonGroup();
        string[] rimPaths = { "%LeftRim", "%FarRim", "%RightRim" };
        for (int rim = 0; rim < _rimButtons.Length; rim++)
        {
            int index = rim;
            string name = DiceRimNames[rim];
            Button button = BindTrickButton(rimPaths[rim], () => SelectDiceRim(index));
            button.Text = $"{char.ToUpperInvariant(name[0])}{name[1..]} · {DiceRimFaces[rim].Top}";
            button.ToggleMode = true;
            button.ButtonGroup = rimGroup;
            if (ShowGuidance)
                button.TooltipText = $"Бортик підсилює грань {DiceRimFaces[rim].Top} першого кубика.";
            _rimButtons[rim] = button;
        }
        _diceHoldBtn = BindTrickButton("%Bounce", PrepareDice, accent: true);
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
        _diceRulesButton = BindTrickButton("%DiceRules",
            () => _diceRulesDialog.PopupCentered(new Vector2I(640, 320)));

        _slotBtn = BindTrickButton("%Slot", () => OpenOptionalLuck("slot"));
        _slotBtn.TooltipText = "Зіграти в автомат, щоб змінити удачу круп'є.";
        _coinBtn = BindTrickButton("%Coin", () => OpenOptionalLuck("coin"));
        _coinBtn.TooltipText = "Підкинути монетку, щоб вплинути на удачу обраного гостя.";
        _exerciseButton = BindTrickButton("%Exercise", OpenRoundExercise);
        _exerciseButton.TooltipText = "Тренування між раундами. Результат не змінює вашу кампанію.";
        BuildLuckHelp();
        _menuBtn = BindTrickButton("%ExitTable", () => ExitToMenuRequested?.Invoke());
        if (PracticeTableMode is not null)
            _menuBtn.Text = "До каталогу";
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

    private Button BindTrickButton(string path, Action callback, bool accent = false)
    {
        Button button = GetNode<Button>(path);
        if (accent)
            NoirTheme.StyleAccent(button, 16);
        else
            NoirTheme.StyleSecondary(button, 16);
        button.Pressed += callback;
        return button;
    }
}
