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
    private DeckSpreadCheck _check = null!;
    private Label _status = null!;
    private Label _spreadLabel = null!;
    private HBoxContainer _optionsBox = null!;
    private Button _retryBtn = null!;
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
        NoirTheme.StyleFullScreen(this, 28);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 14);
        AddChild(root);

        root.AddChild(NoirTheme.Heading("Перевірка колоди", 26));
        _status = NoirTheme.Body("", 17, NoirTheme.Muted);
        _spreadLabel = NoirTheme.Heading("", 24);
        _optionsBox = new HBoxContainer();
        _optionsBox.AddThemeConstantOverride("separation", 10);

        root.AddChild(_status);
        root.AddChild(_spreadLabel);
        root.AddChild(_optionsBox);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", 10);
        _retryBtn = new Button { Text = "Ще раз", CustomMinimumSize = new Vector2(130, 42) };
        _retryBtn.Pressed += () => { _seed += 7; StartNew(); };
        var pauseBtn = new Button { Text = "Пауза", CustomMinimumSize = new Vector2(120, 42) };
        pauseBtn.Pressed += () => { _paused = !_paused; _check.Paused = _paused; Render(); };
        var back = new Button { Text = "Назад", CustomMinimumSize = new Vector2(130, 42) };
        back.Pressed += () => Closed?.Invoke();
        nav.AddChild(_retryBtn);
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
        var cfg = JsonSerializer.Deserialize<DeckSpreadConfig>(
            Godot.FileAccess.GetFileAsString("res://src/table/config/deck-check.json"), JsonOpts)!;
        _check = new DeckSpreadCheck(cfg, new SeededRandom(_seed), _extended);
        _paused = false;
        SfxRequested?.Invoke("deck");
        Render();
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

        _status.Text = _paused
            ? "Пауза · таймер перегляду зупинено."
            : _check.State switch
            {
                DeckSpreadState.Preview => $"Запам'ятайте віяло масті {suit} ({_check.PreviewRemaining:0.0} с) — однієї карти бракує!",
                DeckSpreadState.Choose => $"Якої карти масті {suit} не було у віялі?",
                DeckSpreadState.Correct => $"Вірно! Бракувало карти {RankText(_check.Missing)}{suit}.",
                DeckSpreadState.Wrong => $"Помилка! Бракувало карти {RankText(_check.Missing)}{suit}.",
                _ => "Вправу скасовано."
            };

        _spreadLabel.Text = _check.SpreadVisible
            ? string.Join("   ", _check.Spread.Select(r => $"{RankText(r)}{suit}"))
            : "— Віяло складено —";

        foreach (Node child in _optionsBox.GetChildren())
            child.QueueFree();

        if (_check.State == DeckSpreadState.Choose && !_paused)
        {
            for (int i = 0; i < _check.Options.Count; i++)
            {
                int idx = i;
                var btn = new Button
                {
                    Text = $"{RankText(_check.Options[i])}{suit}",
                    CustomMinimumSize = new Vector2(100, 48)
                };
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
