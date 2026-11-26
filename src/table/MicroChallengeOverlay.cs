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
        NoirTheme.StyleFullScreen(this, 26);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 14);
        AddChild(root);

        root.AddChild(NoirTheme.Heading(_title, 26));
        _status = NoirTheme.Body("", 16, NoirTheme.Muted);
        _board = NoirTheme.Heading("", 21);
        _controls = new HBoxContainer();
        _controls.AddThemeConstantOverride("separation", 10);

        root.AddChild(_status);
        root.AddChild(_board);
        root.AddChild(_controls);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", 10);
        var retry = new Button { Text = "Ще раз", CustomMinimumSize = new Vector2(130, 42) };
        retry.Pressed += () => { _seed += 13; StartChallenge(); };
        var pause = new Button { Text = "Пауза", CustomMinimumSize = new Vector2(120, 42) };
        pause.Pressed += () => { _paused = !_paused; Render(); };
        var back = new Button { Text = "Назад", CustomMinimumSize = new Vector2(130, 42) };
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
            var hold = new Button { Text = "Утримувати рух", CustomMinimumSize = new Vector2(200, 48) };
            hold.ButtonDown += () => { if (!_paused) _challenge.Holding = true; };
            hold.ButtonUp += () => _challenge.Holding = false;
            _controls.AddChild(hold);
        }
        else if (_input == MicroInput.Trace)
        {
            var grab = new Button { Text = "Взяти фішку", CustomMinimumSize = new Vector2(150, 48) };
            grab.Pressed += () => { _challenge.TryGrabTrace(_challenge.Cursor); Render(); };
            _controls.AddChild(grab);

            var step = new Button { Text = "Вести до точки", CustomMinimumSize = new Vector2(180, 48) };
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
                    ? $"Стос {i + 1} / {_challenge.Denominations[i]}"
                    : _input == MicroInput.Track
                        ? $"Позиція {i + 1}"
                        : $"Цифра {i + 1}";
                var btn = new Button { Text = label, CustomMinimumSize = new Vector2(130, 48) };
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

        _status.Text = _challenge.Finished
            ? (_challenge.Success ? $"Успіх! {_challenge.Reason}" : $"Невдача: {_challenge.Reason}")
            : $"Залишилось часу: {_challenge.Remaining:0.0} с · Крок {_challenge.Step}";

        _board.Text = _input switch
        {
            MicroInput.Hold => $"Гість: {(_challenge.Holding ? "РУХ" : "СПОКІЙ")} · Експозиція {_challenge.Exposure * 100:0}%",
            MicroInput.Memory => _challenge.Elapsed < _challenge.ObserveSeconds
                ? "Запам'ятайте порядок: " + string.Join("  ", _challenge.Sequence.Select(n => n + 1))
                : "Відтворіть порядок кнопками нижче.",
            MicroInput.Track => _challenge.TrackReady
                ? "Перестановки завершено — оберіть позицію десятки (1–4)."
                : "Слідкуйте за десяткою: " + string.Join("  ", Enumerable.Range(0, 4).Select(s => $"[{s + 1}:{_challenge.CardAt(s)}]")),
            MicroInput.Search => "Ставки на столі: " + string.Join("  ", Enumerable.Range(0, 4).Select(s => $"Стос {s + 1}: {_challenge.VisibleAmount(s)}")),
            MicroInput.Trace => $"Фішка ({_challenge.Cursor.X:0.00}, {_challenge.Cursor.Y:0.00}) · Прогрес утримання {_challenge.TraceDwellProgress * 100:0}%",
            _ => ""
        };
    }
}
