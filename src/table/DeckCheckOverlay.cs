using System.Text.Json;
using Godot;
using House.Core;
using House.Screens;
using House.Table.Logic;

namespace House.Table;

public partial class DeckCheckOverlay : PanelContainer
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly bool _extended;
    private int _seed;
    private DeckSpreadConfig _config = null!;
    private DeckSpreadCheck _check = null!;
    private Label _status = null!;
    private ProgressBar _timerBar = null!;
    private Control _fanStage = null!;
    private HBoxContainer _optionsBox = null!;
    private bool _paused;

    public event Action? Closed;
    public event Action<string>? SfxRequested;

    public DeckCheckOverlay(bool extended, int seed = 31)
    {
        _extended = extended;
        _seed = seed;
    }

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        SetAnchorsPreset(LayoutPreset.FullRect);
        NoirTheme.AddBackdrop(this, 0.45f);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(1060, 560) };
        card.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(NoirTheme.CardBg, 28, NoirTheme.Gold));
        center.AddChild(card);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 16);
        card.AddChild(root);

        root.AddChild(NoirTheme.Heading("Перевірка колоди", 28));
        _status = NoirTheme.Body("", 17, NoirTheme.Cream);
        root.AddChild(_status);

        _timerBar = NoirTheme.GaugeBar(new Vector2(0, 14), NoirTheme.Gold);
        _timerBar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(_timerBar);

        _fanStage = new Control { CustomMinimumSize = new Vector2(980, 220), SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddChild(_fanStage);

        _optionsBox = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _optionsBox.AddThemeConstantOverride("separation", 14);
        root.AddChild(_optionsBox);

        var nav = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        nav.AddThemeConstantOverride("separation", 12);
        var retry = NoirTheme.StylePrimary(new Button { Text = "Ще раз", CustomMinimumSize = new Vector2(150, 44) }, 16);
        retry.Pressed += () => { _seed += 7; StartNew(); };
        var pauseBtn = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(130, 44) });
        pauseBtn.Pressed += () => { _paused = !_paused; _check.Paused = _paused; Render(); };
        var back = NoirTheme.StyleSecondary(new Button { Text = "До каталогу", CustomMinimumSize = new Vector2(150, 44) });
        back.Pressed += () => Closed?.Invoke();
        nav.AddChild(retry);
        nav.AddChild(pauseBtn);
        nav.AddChild(back);
        root.AddChild(nav);

        StartNew();
    }

    public override void _Process(double delta)
    {
        if (_check is null || _paused)
            return;
        DeckSpreadState before = _check.State;
        _check.Tick(delta);
        if (_check.State != before || _check.State == DeckSpreadState.Preview)
            Render();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false })
        {
            _paused = !_paused;
            _check.Paused = _paused;
            Render();
            GetViewport().SetInputAsHandled();
        }
    }

    private void StartNew()
    {
        _config = JsonSerializer.Deserialize<DeckSpreadConfig>(
            Godot.FileAccess.GetFileAsString("res://src/table/config/deck-check.json"), JsonOpts)!;
        _check = new DeckSpreadCheck(_config, new SeededRandom(_seed), _extended);
        _paused = false;
        SfxRequested?.Invoke("deck");
        RebuildFanCards();
        Render();
    }

    private void RebuildFanCards()
    {
        foreach (Node child in _fanStage.GetChildren())
            child.QueueFree();

        int count = _check.Spread.Count;
        float spacing = 74f;
        float startX = (980f - (count - 1) * spacing - 78f) * 0.5f;
        for (int i = 0; i < count; i++)
        {
            var cardView = new CardView(new Card(_check.Spread[i], _check.Suit));
            float arch = (float)Math.Abs(i - (count - 1) / 2.0) * 4.5f;
            cardView.Position = new Vector2(startX + i * spacing, 38f + arch);
            _fanStage.AddChild(cardView);
        }
    }

    private void Render()
    {
        string suit = _check.Suit switch
        {
            CardSuit.Clubs => "♣",
            CardSuit.Diamonds => "♦",
            CardSuit.Hearts => "♥",
            _ => "♠"
        };

        double totalPreview = _config.PreviewSeconds + (_extended ? _config.ExtendedBonus : 0);
        _timerBar.Value = _check.State == DeckSpreadState.Preview
            ? (_check.PreviewRemaining / Math.Max(0.1, totalPreview)) * 100.0
            : 0;

        _status.Text = _paused
            ? "Пауза · таймер перегляду зупинено."
            : _check.State switch
            {
                DeckSpreadState.Preview => $"Запам'ятайте віяло масті {suit} ({_check.PreviewRemaining:0.0} с) — однієї карти бракує!",
                DeckSpreadState.Choose => $"Віяло складено! Якої карти масті {suit} не було?",
                DeckSpreadState.Correct => $"Вірно! Бракувало карти {RankText(_check.Missing)}{suit}.",
                DeckSpreadState.Wrong => $"Помилка! Насправді бракувало карти {RankText(_check.Missing)}{suit}.",
                _ => "Вправу скасовано."
            };

        foreach (Node child in _fanStage.GetChildren())
        {
            if (child is CardView cv)
                cv.Modulate = _check.SpreadVisible ? Colors.White : new Color(1, 1, 1, 0.14f);
        }

        foreach (Node child in _optionsBox.GetChildren())
            child.QueueFree();

        if (_check.State == DeckSpreadState.Choose && !_paused)
        {
            for (int i = 0; i < _check.Options.Count; i++)
            {
                int idx = i;
                var btn = NoirTheme.StylePrimary(new Button
                {
                    Text = $"{RankText(_check.Options[i])}{suit}",
                    CustomMinimumSize = new Vector2(120, 54)
                }, 20);
                btn.Pressed += () =>
                {
                    _check.Choose(idx);
                    SfxRequested?.Invoke(_check.State == DeckSpreadState.Correct ? "success" : "warning");
                    Render();
                };
                _optionsBox.AddChild(btn);
            }
        }
    }

    private static string RankText(CardRank rank) => rank switch
    {
        CardRank.Ace => "Т",
        CardRank.Jack => "В",
        CardRank.Queen => "Д",
        CardRank.King => "К",
        _ => ((int)rank).ToString()
    };
}
