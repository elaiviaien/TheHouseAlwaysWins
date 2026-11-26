using System.Text.Json;
using Godot;
using House.Core;
using House.Screens;
using House.Table.Logic;

namespace House.Table;

public partial class MicroChallengeOverlay : PanelContainer
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly MicroInput _input;
    private readonly string _title;
    private int _seed;
    private MicroChallenge _challenge = null!;
    private Label _status = null!;
    private Label _board = null!;
    private ProgressBar _timeBar = null!;
    private ProgressBar _metricBar = null!;
    private Label _metricLabel = null!;
    private HBoxContainer _controls = null!;
    private bool _paused;

    public event Action? Closed;
    public event Action<string>? SfxRequested;

    public MicroChallengeOverlay(MicroInput input, string title, int seed = 53)
    {
        _input = input;
        _title = title;
        _seed = seed;
    }

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        SetAnchorsPreset(LayoutPreset.FullRect);
        NoirTheme.AddBackdrop(this, 0.42f);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(820, 480) };
        card.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(NoirTheme.CardBg, 28, NoirTheme.Gold));
        center.AddChild(card);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 16);
        card.AddChild(root);

        root.AddChild(NoirTheme.Heading(_title, 28));
        _status = NoirTheme.Body("", 16, NoirTheme.Muted);
        root.AddChild(_status);

        _timeBar = NoirTheme.GaugeBar(new Vector2(0, 14), NoirTheme.Gold);
        _timeBar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(_timeBar);

        var stageBox = new PanelContainer { CustomMinimumSize = new Vector2(0, 120), SizeFlagsVertical = SizeFlags.ExpandFill };
        stageBox.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("0d1613e8"), 20));
        _board = NoirTheme.Heading("", 22);
        _board.HorizontalAlignment = HorizontalAlignment.Center;
        _board.VerticalAlignment = VerticalAlignment.Center;
        stageBox.AddChild(_board);
        root.AddChild(stageBox);

        _metricLabel = NoirTheme.Body("", 14, NoirTheme.Cream);
        root.AddChild(_metricLabel);
        _metricBar = NoirTheme.GaugeBar(new Vector2(0, 16), new Color("53c7a2"));
        _metricBar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(_metricBar);

        _controls = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _controls.AddThemeConstantOverride("separation", 12);
        root.AddChild(_controls);

        var nav = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        nav.AddThemeConstantOverride("separation", 12);
        var retry = NoirTheme.StyleSecondary(new Button { Text = "Ще раз", CustomMinimumSize = new Vector2(130, 42) });
        retry.Pressed += () => { _seed += 13; StartChallenge(); };
        var pause = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(120, 42) });
        pause.Pressed += () => { _paused = !_paused; Render(); };
        var back = NoirTheme.StyleSecondary(new Button { Text = "До каталогу", CustomMinimumSize = new Vector2(140, 42) });
        back.Pressed += () => Closed?.Invoke();
        nav.AddChild(retry);
        nav.AddChild(pause);
        nav.AddChild(back);
        root.AddChild(nav);

        StartChallenge();
    }

    public override void _Process(double delta)
    {
        if (_challenge is null || _challenge.Finished)
            return;
        _challenge.Tick(delta, _paused);
        if (_challenge.Finished)
            SfxRequested?.Invoke(_challenge.Success ? "success" : "warning");
        Render();
    }

    private void StartChallenge()
    {
        var cfg = JsonSerializer.Deserialize<MicroChallengeConfig>(
            Godot.FileAccess.GetFileAsString("res://src/table/config/micro-challenges.json"), JsonOpts)!;
        _challenge = new MicroChallenge(_input, cfg, new SeededRandom(_seed));
        _paused = false;
        RebuildControls();
        Render();
    }

    private void RebuildControls()
    {
        foreach (Node child in _controls.GetChildren())
            child.QueueFree();

        if (_input == MicroInput.Hold)
        {
            var hold = NoirTheme.StylePrimary(new Button { Text = "Утримувати рух", CustomMinimumSize = new Vector2(260, 54) }, 18);
            hold.ButtonDown += () => { if (!_paused) _challenge.Holding = true; };
            hold.ButtonUp += () => _challenge.Holding = false;
            _controls.AddChild(hold);
        }
        else if (_input == MicroInput.Trace)
        {
            var grab = NoirTheme.StyleSecondary(new Button { Text = "Взяти фішку", CustomMinimumSize = new Vector2(170, 50) }, 16);
            grab.Pressed += () => { _challenge.TryGrabTrace(_challenge.Cursor); Render(); };
            _controls.AddChild(grab);

            var step = NoirTheme.StylePrimary(new Button { Text = "Вести до контрольної точки", CustomMinimumSize = new Vector2(260, 50) }, 16);
            step.Pressed += () =>
            {
                _challenge.SetPointer(Math.Min(0.9, _challenge.Cursor.X + 0.14), 0.5);
                Render();
            };
            _controls.AddChild(step);
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                int choice = i;
                string label = _input == MicroInput.Search
                    ? $"Стос {i + 1} · {_challenge.Denominations[i]}"
                    : _input == MicroInput.Track
                        ? $"Позиція {i + 1}"
                        : $"Цифра {i + 1}";
                var btn = NoirTheme.StylePrimary(new Button { Text = label, CustomMinimumSize = new Vector2(150, 52) }, 16);
                btn.Pressed += () =>
                {
                    if (!_paused && !_challenge.Finished)
                    {
                        _challenge.Submit(choice);
                        Render();
                    }
                };
                _controls.AddChild(btn);
            }
        }
    }

    private void Render()
    {
        if (_paused)
        {
            _status.Text = "Пауза · таймер вправи зупинено.";
            return;
        }

        double total = Math.Max(0.1, _challenge.Remaining + _challenge.Elapsed);
        _timeBar.Value = (_challenge.Remaining / total) * 100.0;
        _status.Text = _challenge.Finished
            ? (_challenge.Success ? $"Успіх! {_challenge.Reason}" : $"Невдача: {_challenge.Reason}")
            : $"Залишилось часу: {_challenge.Remaining:0.0} с · Крок {_challenge.Step}";

        _metricLabel.Text = _input == MicroInput.Trace
            ? $"Прогрес утримання на точці: {_challenge.TraceDwellProgress * 100:0}%"
            : $"Ризик викриття: {_challenge.Exposure * 100:0}%";
        _metricBar.Value = _input == MicroInput.Trace ? _challenge.TraceDwellProgress * 100.0 : _challenge.Exposure * 100.0;

        _board.Text = _input switch
        {
            MicroInput.Hold => _challenge.Holding ? "Рух активний — відпустіть, коли гість повернеться!" : "Гість відвернувся — затисніть кнопку нижче.",
            MicroInput.Memory => _challenge.Elapsed < _challenge.ObserveSeconds
                ? "Запам'ятайте порядок:   " + string.Join("   ·   ", _challenge.Sequence.Select(n => n + 1))
                : "Відтворіть порядок кнопками нижче.",
            MicroInput.Track => _challenge.TrackReady
                ? "Перестановки завершено — оберіть позицію десятки (1–4)."
                : "Слідкуйте за десяткою:   " + string.Join("    ", Enumerable.Range(0, 4).Select(s => $"[{s + 1}: {_challenge.CardAt(s)}]")),
            MicroInput.Search => "Ставки на столі:   " + string.Join("    ", Enumerable.Range(0, 4).Select(s => $"Стос {s + 1}: {_challenge.VisibleAmount(s)}")),
            MicroInput.Trace => $"Фішка ({_challenge.Cursor.X:0.00}, {_challenge.Cursor.Y:0.00}) · Тримайте на контрольній точці",
            _ => ""
        };
    }
}
