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
    private Button _pauseButton = null!;
    private Button _retryButton = null!;
    private bool _paused;
    private Button _readyButton = null!;
    private Button _returnButton = null!;
    private readonly TrickExercise? _trick;
    private string? _failureFeedback;

    public event Action? Closed;
    public event Action<string>? SfxRequested;
    public bool? Result => _check?.State switch
    {
        DeckSpreadState.Correct => true,
        DeckSpreadState.Wrong => false,
        _ => null
    };

    private readonly string _backText;

    public DeckCheckOverlay(bool extended, int seed = 31, string backText = "До каталогу", TrickExercise? trick = null)
    {
        _backText = backText;
        _trick = trick;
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

        string title = _trick is null ? "Перевірка колоди" : $"Перевірка колоди · {_trick.Title}";
        root.AddChild(NoirTheme.Heading(title, 28));
        _status = NoirTheme.Body("", 17, NoirTheme.Cream);
        root.AddChild(_status);

        _timerBar = NoirTheme.GaugeBar(new Vector2(0, 14), NoirTheme.Gold);
        _timerBar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(_timerBar);

        _fanStage = new Control { CustomMinimumSize = new Vector2(0, 180), SizeFlagsVertical = SizeFlags.ExpandFill };
        _fanStage.Resized += LayoutFan;
        root.AddChild(_fanStage);

        _optionsBox = new HBoxContainer { Name = "DeckAnswers", Alignment = BoxContainer.AlignmentMode.Center };
        _optionsBox.AddThemeConstantOverride("separation", 14);
        root.AddChild(_optionsBox);

        var nav = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        nav.AddThemeConstantOverride("separation", 12);
        _retryButton = NoirTheme.StylePrimary(new Button { Text = "Ще раз", CustomMinimumSize = new Vector2(150, 44) }, 16);
        _retryButton.Pressed += () => { _seed += 7; ShowInstructions(); };
        _readyButton = NoirTheme.StylePrimary(new Button { Text = "Готовий", CustomMinimumSize = new Vector2(150, 44) }, 16);
        _readyButton.Pressed += StartNew;
        nav.AddChild(_readyButton);
        _pauseButton = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(140, 44) });
        _pauseButton.Pressed += TogglePause;
        _returnButton = NoirTheme.StyleSecondary(new Button
        {
            Text = _trick?.ExitText(null) ?? _backText, CustomMinimumSize = new Vector2(150, 44)
        });
        _returnButton.Pressed += () => Closed?.Invoke();
        nav.AddChild(_retryButton);
        nav.AddChild(_pauseButton);
        nav.AddChild(_returnButton);
        root.AddChild(nav);

        ShowInstructions();
    }

    private void ShowInstructions()
    {
        _check = null!;
        _failureFeedback = null;
        _readyButton.Show();
        _timerBar.Hide();
        _fanStage.Hide();
        _optionsBox.Hide();
        _pauseButton.Hide();
        _retryButton.Hide();
        _status.Text = "Запам’ятайте карти однієї масті. Коли віяло закриється, оберіть карту, якої бракувало.";
        _readyButton.GrabFocus();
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
        if (_check is not null && (_trick is null || Result is null) && input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false })
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
        }
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _check.Paused = _paused;
        Render();
    }

    private void StartNew()
    {
        _config = JsonSerializer.Deserialize<DeckSpreadConfig>(
            Godot.FileAccess.GetFileAsString("res://src/table/config/deck-check.json"), JsonOpts)!;
        _check = new DeckSpreadCheck(_config, new SeededRandom(_seed), _extended);
        _paused = false;
        _readyButton.Hide();
        _timerBar.Show();
        _fanStage.Show();
        _optionsBox.Show();
        _pauseButton.Show();
        _retryButton.Visible = _trick is null;
        SfxRequested?.Invoke("deck");
        RebuildFanCards();
        BuildAnswers();
        Render();
    }

    private void RebuildFanCards()
    {
        foreach (Node child in _fanStage.GetChildren())
        {
            _fanStage.RemoveChild(child);
            child.QueueFree();
        }

        foreach (CardRank rank in _check.Spread)
            _fanStage.AddChild(new CardView(new Card(rank, _check.Suit)));
        LayoutFan();
    }

    private void LayoutFan()
    {
        int count = _fanStage.GetChildCount();
        if (count == 0)
            return;

        float width = _fanStage.GetChild<CardView>(0).CustomMinimumSize.X;
        float spacing = Math.Clamp((_fanStage.Size.X - width) / Math.Max(count - 1, 1), 0f, width + 4f);
        float startX = (_fanStage.Size.X - (count - 1) * spacing - width) / 2;
        for (int i = 0; i < count; i++)
        {
            var card = _fanStage.GetChild<CardView>(i);
            float arch = Math.Abs(i - (count - 1) / 2f) * 3f;
            card.Position = new Vector2(startX + i * spacing, (_fanStage.Size.Y - card.CustomMinimumSize.Y) / 2 - 8 + arch);
        }
    }

    private void BuildAnswers()
    {
        foreach (Node child in _optionsBox.GetChildren())
        {
            _optionsBox.RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < _check.Options.Count; i++)
        {
            int choice = i;
            var button = NoirTheme.StylePrimary(new Button
            {
                Text = RankText(_check.Options[i]) + SuitText(_check.Suit),
                CustomMinimumSize = new Vector2(120, 54)
            }, 20);
            button.Pressed += () =>
            {
                if (_paused || _check.State != DeckSpreadState.Choose)
                    return;
                _check.Choose(choice);
                SfxRequested?.Invoke(_check.State == DeckSpreadState.Correct ? "success" : "warning");
                Render();
                (_trick is null ? _retryButton : _returnButton).GrabFocus();
            };
            _optionsBox.AddChild(button);
        }
    }

    private void Render()
    {
        string suit = SuitText(_check.Suit);
        double totalPreview = _config.PreviewSeconds + (_extended ? _config.ExtendedBonus : 0);
        _pauseButton.Text = _paused ? "Продовжити" : "Пауза";
        _timerBar.Visible = _check.State == DeckSpreadState.Preview;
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

        if (_trick is not null && Result is bool passed)
        {
            _pauseButton.Hide();
            _returnButton.Text = _trick.ExitText(passed);
            if (!passed)
            {
                _failureFeedback ??= _trick.RecordFailure(false);
                _status.Text += $" {_failureFeedback}";
            }
        }

        for (int i = 0; i < _fanStage.GetChildCount(); i++)
        {
            var card = _fanStage.GetChild<CardView>(i);
            card.SetFace(!_paused && _check.SpreadVisible ? new Card(_check.Spread[i], _check.Suit) : null);
        }

        bool answering = !_paused && _check.State == DeckSpreadState.Choose;
        bool focusAnswer = answering && !_optionsBox.Visible;
        _optionsBox.Visible = answering;
        if (focusAnswer)
            _optionsBox.GetChild<Button>(0).GrabFocus();
    }

    private static string SuitText(CardSuit suit) => suit switch
    {
        CardSuit.Clubs => "♣",
        CardSuit.Diamonds => "♦",
        CardSuit.Hearts => "♥",
        _ => "♠"
    };

    private static string RankText(CardRank rank) => rank switch
    {
        CardRank.Ace => "Т",
        CardRank.Jack => "В",
        CardRank.Queen => "Д",
        CardRank.King => "К",
        _ => ((int)rank).ToString()
    };
}
