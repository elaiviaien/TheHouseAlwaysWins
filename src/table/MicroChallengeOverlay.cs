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
    private readonly bool _inShift;
    private readonly bool _assisted;
    private readonly bool _easyBounce;
    private readonly string _backText;
    private bool _started;
    private Button _readyButton = null!;
    private HBoxContainer? _gazeLights;
    private readonly List<TextureRect> _gazeChips = new();
    private static readonly Color[] GazeColors = { new("71dfad"), NoirTheme.Gold, new("ff8a80") };
    private Button? _memoryConfirm;
    private Button? _memoryErase;

    private sealed record AssistRules(double HoldSeconds, double GazePeriod, double GazeSafeSeconds,
        double WarningSeconds, double ExposureLimit, int BounceNodes, double BounceRadius,
        double BounceDwell, double BounceSeconds);
    internal MicroChallenge Challenge => _challenge;
    private readonly string _successAction;
    private readonly Func<bool, string>? _recordFailure;
    private int _seed;
    private MicroChallenge _challenge = null!;
    private Label _status = null!;
    private Label _board = null!;
    private ProgressBar _timeBar = null!;
    private ProgressBar? _holdProgress;
    private Label? _holdProgressLabel;
    private Button? _holdButton;
    private Control? _traceSurface;
    private Button? _traceGrab;
    private bool _tracePointer;
    private Control? _trackSurface;
    private Control? _timingSurface;
    private Button? _timingButton;
    private readonly List<CardView> _trackCards = new();
    private readonly List<Button> _choices = new();
    private ProgressBar _metricBar = null!;
    private Label _metricLabel = null!;
    private HBoxContainer _controls = null!;
    private Button _pauseButton = null!;
    private Button _back = null!;
    private bool _paused;
    private string? _failureFeedback;

    public event Action? Closed;
    public event Action<string>? SfxRequested;
    public bool? Result => _challenge is { Finished: true } ? _challenge.Success : null;

    public MicroChallengeOverlay(MicroInput input, string title, int seed = 53, bool inShift = false,
        string successAction = "До столу", Func<bool, string>? recordFailure = null,
        bool assisted = false, bool easyBounce = false, string backText = "До каталогу")
    {
        _input = input;
        _title = title;
        _inShift = inShift;
        _successAction = successAction;
        _recordFailure = recordFailure;
        _assisted = assisted;
        _easyBounce = easyBounce;
        _backText = backText;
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
        _board.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var stageBody = new VBoxContainer();
        if (_input == MicroInput.Hold)
            stageBody.AddChild(BuildGazeLights());
        stageBody.AddChild(_board);
        stageBox.AddChild(stageBody);
        root.AddChild(stageBox);

        if (_input == MicroInput.Trace)
        {
            _traceSurface = new Control { Name = "TraceBoard", CustomMinimumSize = new Vector2(0, 175), SizeFlagsVertical = SizeFlags.ExpandFill };
            _traceSurface.Draw += DrawTrace;
            _traceSurface.GuiInput += TraceInput;
            _traceSurface.Resized += _traceSurface.QueueRedraw;
            stageBody.AddChild(_traceSurface);
        }
        else if (_input == MicroInput.Track)
        {
            _trackSurface = new Control { CustomMinimumSize = new Vector2(0, 142), SizeFlagsVertical = SizeFlags.ExpandFill };
            stageBody.AddChild(_trackSurface);
            for (int i = 0; i < 4; i++)
            {
                var cardView = new CardView(null);
                _trackCards.Add(cardView);
                _trackSurface.AddChild(cardView);
            }
            _trackSurface.Resized += RenderTrack;
        }
        else if (_input == MicroInput.Timing)
        {
            _timingSurface = new Control { CustomMinimumSize = new Vector2(0, 58), SizeFlagsVertical = SizeFlags.ExpandFill };
            _timingSurface.Draw += DrawTiming;
            _timingSurface.Resized += _timingSurface.QueueRedraw;
            stageBody.AddChild(_timingSurface);
        }
        else
        {
            _board.SizeFlagsVertical = SizeFlags.ExpandFill;
        }

        if (_input == MicroInput.Hold)
        {
            _holdProgressLabel = NoirTheme.Body("", 14, NoirTheme.Cream);
            root.AddChild(_holdProgressLabel);
            _holdProgress = NoirTheme.GaugeBar(new Vector2(0, 14), NoirTheme.Gold);
            root.AddChild(_holdProgress);
        }

        _metricLabel = NoirTheme.Body("", 14, NoirTheme.Cream);
        root.AddChild(_metricLabel);
        _metricBar = NoirTheme.GaugeBar(new Vector2(0, 16), new Color("53c7a2"));
        _metricBar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(_metricBar);

        _controls = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _controls.AddThemeConstantOverride("separation", 12);
        root.AddChild(_controls);

        if (_input == MicroInput.Memory)
        {
            var memoryActions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            memoryActions.AddThemeConstantOverride("separation", 12);
            _memoryErase = NoirTheme.StyleSecondary(new Button { Text = "Стерти цифру" });
            _memoryErase.Pressed += () => { _challenge.EraseMemoryDigit(); Render(); };
            _memoryConfirm = NoirTheme.StylePrimary(new Button { Text = "Підтвердити код" });
            _memoryConfirm.Pressed += () => { _challenge.ConfirmMemory(); Render(); };
            memoryActions.AddChild(_memoryErase);
            memoryActions.AddChild(_memoryConfirm);
            root.AddChild(memoryActions);
        }

        var nav = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        nav.AddThemeConstantOverride("separation", 12);
        _readyButton = NoirTheme.StylePrimary(new Button { Text = "Готовий", CustomMinimumSize = new Vector2(160, 46) });
        _readyButton.Pressed += Begin;
        nav.AddChild(_readyButton);
        var retry = NoirTheme.StyleSecondary(new Button { Text = "Ще раз", CustomMinimumSize = new Vector2(130, 42) });
        retry.Pressed += () => { _seed += 13; StartChallenge(); };
        _pauseButton = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(140, 42) });
        _pauseButton.Pressed += TogglePause;
        _back = NoirTheme.StyleSecondary(new Button { Text = _inShift ? "Відмовитися" : _backText, CustomMinimumSize = new Vector2(140, 42) });
        _back.Pressed += () => Closed?.Invoke();
        if (!_inShift)
            nav.AddChild(retry);
        else
            retry.QueueFree();
        nav.AddChild(_pauseButton);
        nav.AddChild(_back);
        root.AddChild(nav);

        StartChallenge();
    }

    public override void _Process(double delta)
    {
        if (!_started || _challenge is null || _challenge.Finished)
            return;
        _challenge.Tick(delta, _paused);
        if (_challenge.Finished)
            SfxRequested?.Invoke(_challenge.Success ? "success" : "warning");
        Render();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut)
        {
            if (_input == MicroInput.Trace && _challenge is { Holding: true })
                TogglePause();
            else
                _challenge?.ReleaseControls();
        }
    }

    public override void _Input(InputEvent input)
    {
        if (!_started)
            return;

        if (_input == MicroInput.Memory && !_paused && !_challenge.Finished && input is InputEventKey memoryKey)
        {
            int digit = memoryKey.Keycode switch
            {
                Key.Key1 or Key.Kp1 => 0, Key.Key2 or Key.Kp2 => 1,
                Key.Key3 or Key.Kp3 => 2, Key.Key4 or Key.Kp4 => 3,
                _ => -1
            };
            if (digit >= 0 || memoryKey.Keycode == Key.Backspace)
            {
                GetViewport().SetInputAsHandled();
                if (memoryKey.Pressed && !memoryKey.Echo)
                {
                    if (digit >= 0)
                        _challenge.Submit(digit);
                    else
                        _challenge.EraseMemoryDigit();
                    Render();
                }
                return;
            }
        }

        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false })
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!_started || _traceSurface is null || _paused || _challenge.Finished)
            return;

        if (!_tracePointer && _challenge.Holding && input is InputEventKey key)
        {
            int direction = key.Keycode switch { Key.Left => 0, Key.Up => 1, Key.Down => 2, Key.Right => 3, _ => -1 };
            if (direction >= 0)
            {
                _challenge.SetDirection(direction, key.Pressed);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void TogglePause()
    {
        _paused = !_paused;
        if (_paused)
        {
            _tracePointer = false;
            _challenge.Tick(0, paused: true);
        }
        Render();
        if (_paused)
            _pauseButton.GrabFocus();
        else if (_holdButton is { Disabled: false })
            _holdButton.GrabFocus();
        else if (_traceGrab is { Disabled: false })
            _traceGrab.GrabFocus();
    }

    private void StartChallenge()
    {
        var cfg = JsonSerializer.Deserialize<MicroChallengeConfig>(
            Godot.FileAccess.GetFileAsString("res://src/table/config/micro-challenges.json"), JsonOpts)!;
        if ((_assisted && _input == MicroInput.Hold) || _easyBounce)
        {
            var rules = JsonSerializer.Deserialize<AssistRules>(
                Godot.FileAccess.GetFileAsString("res://src/table/config/micro-challenge-assists.json"), JsonOpts)!;
            cfg = _easyBounce
                ? cfg with
                {
                    ForgivingTrace = true,
                    Depth = cfg.Depth with { TraceNodes = rules.BounceNodes, TraceRadius = rules.BounceRadius,
                        TraceDwell = rules.BounceDwell, TraceSeconds = rules.BounceSeconds }
                }
                : cfg with
                {
                    HoldSeconds = rules.HoldSeconds, GazePeriod = rules.GazePeriod,
                    GazeSafeSeconds = rules.GazeSafeSeconds,
                    Depth = cfg.Depth with { WarningSeconds = rules.WarningSeconds, ExposureLimit = rules.ExposureLimit }
                };
        }
        _challenge = new MicroChallenge(_input, cfg, new SeededRandom(_seed));
        _started = false;
        _paused = false;
        _tracePointer = false;
        _failureFeedback = null;
        RebuildControls();
        Render();
        _readyButton.GrabFocus();
    }

    private void Begin()
    {
        if (_started)
            return;
        _started = true;
        Render();
        (_holdButton ?? _traceGrab ?? _timingButton ?? _choices.FirstOrDefault())?.GrabFocus();
    }

    private void RebuildControls()
    {
        _choices.Clear();
        foreach (Node child in _controls.GetChildren())
        {
            _controls.RemoveChild(child);
            child.QueueFree();
        }

        if (_input == MicroInput.Hold)
        {
            _holdButton = NoirTheme.StylePrimary(new Button { Text = "Утримувати рух", CustomMinimumSize = new Vector2(260, 54) }, 18);
            _holdButton.ButtonDown += () =>
            {
                if (!_paused && !_challenge.Finished)
                    _challenge.Holding = true;
            };
            _holdButton.ButtonUp += () => _challenge.Holding = false;
            _holdButton.FocusExited += () => _challenge.Holding = false;
            _controls.AddChild(_holdButton);
            _holdButton.GrabFocus();
        }
        else if (_input == MicroInput.Trace)
        {
            _traceGrab = NoirTheme.StylePrimary(new Button { Text = "Взяти фішку для руху стрілками", CustomMinimumSize = new Vector2(260, 50) }, 16);
            _traceGrab.Pressed += () =>
            {
                if (!_paused)
                    _challenge.TryGrabTrace();
                Render();
            };
            _controls.AddChild(_traceGrab);
            _traceGrab.GrabFocus();
        }
        else if (_input == MicroInput.Timing)
        {
            _timingButton = NoirTheme.StylePrimary(new Button { Text = "Подати імпульс", CustomMinimumSize = new Vector2(240, 50) });
            _timingButton.Pressed += () =>
            {
                if (!_paused && !_challenge.Finished)
                {
                    _challenge.Submit();
                    Render();
                }
            };
            _controls.AddChild(_timingButton);
            _timingButton.GrabFocus();
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                int choice = i;
                var btn = NoirTheme.StylePrimary(new Button { CustomMinimumSize = new Vector2(150, 52) }, 16);
                btn.Pressed += () =>
                {
                    if (!_paused && !_challenge.Finished)
                    {
                        _challenge.Submit(choice);
                        Render();
                    }
                };
                _controls.AddChild(btn);
                _choices.Add(btn);
            }
        }
    }

    private void Render()
    {
        _readyButton.Visible = !_started;
        _controls.Visible = _pauseButton.Visible = _timeBar.Visible = _started;
        if (_gazeLights is not null)
            _gazeLights.Visible = !_paused && !_challenge.Finished;
        if (_holdProgress is not null && _holdProgressLabel is not null)
            _holdProgress.Visible = _holdProgressLabel.Visible = _started;
        if (_memoryConfirm is not null && _memoryErase is not null)
        {
            _memoryConfirm.Visible = _memoryErase.Visible = _started && !_challenge.Preview && !_challenge.Finished;
            _memoryConfirm.Disabled = _paused || !_challenge.MemoryReady;
            _memoryErase.Disabled = _paused || _challenge.Step == 0;
        }
        if (!_started)
        {
            UpdateGazeLights(-1);
            _metricBar.Hide();
            _metricLabel.Hide();
            _status.Text = "Таймер почнеться після «Готовий».";
            _board.Text = _input switch
            {
                MicroInput.Hold => "Тримайте на зелену фішку. На жовту відпустіть і дочекайтеся наступної зеленої.",
                MicroInput.Memory => "Запам’ятайте чотири цифри. Введіть їх по порядку та підтвердьте код.",
                MicroInput.Track => "Запам’ятайте місце десятки. Стежте за картою й оберіть її нову позицію.",
                MicroInput.Search => "Запам’ятайте ставки. Оберіть змінений стос і вкажіть його початкову суму.",
                MicroInput.Trace when _easyBounce => "Проведіть фішку через три точки. Можна відпустити і продовжити з того самого місця.",
                MicroInput.Trace => "Візьміть фішку, ведіть по лінії й затримуйтеся на кожній точці.",
                MicroInput.Timing => "Подавайте імпульс, коли мітка заходить у золотий сектор.",
                _ => "Виконайте вправу за підказкою."
            };
            return;
        }

        if (Result is false && _failureFeedback is null && _recordFailure is not null)
            _failureFeedback = _recordFailure(_challenge.Exposure >= _challenge.Rules.ExposureLimit);

        _pauseButton.Text = _paused ? "Продовжити" : "Пауза";
        if (_holdButton is not null)
            _holdButton.Disabled = _paused || _challenge.Finished;
        if (_traceGrab is not null)
            _traceGrab.Disabled = _paused || _challenge.Finished || _challenge.Holding;
        if (_timingButton is not null)
            _timingButton.Disabled = _paused || _challenge.Finished;
        if (_inShift)
        {
            string label = Result is true ? _successAction : Result is false ? "До столу" : "Відмовитися";
            if (_back.Text != label)
            {
                _back.Text = label;
                if (_challenge.Finished)
                    _back.GrabFocus();
            }
        }
        for (int i = 0; i < _choices.Count; i++)
        {
            _choices[i].Disabled = _paused || _challenge.Preview || _challenge.Finished || _challenge.MemoryReady;
            _choices[i].Text = _input switch
            {
                MicroInput.Search when _challenge.Step == 0 => $"Стос {i + 1}",
                MicroInput.Search => $"Сума {_challenge.Denominations[i]}",
                MicroInput.Track => $"Позиція {i + 1}",
                _ => $"Цифра {i + 1}"
            };
        }
        _traceSurface?.QueueRedraw();
        _timingSurface?.QueueRedraw();
        RenderTrack();
        _board.Modulate = _paused ? Colors.Transparent : Colors.White;
        if (_gazeLights is not null)
            UpdateGazeLights(!_challenge.SafeGaze ? 2 : _challenge.GazeWarning ? 1 : 0);

        if (_paused)
        {
            _status.Text = "Пауза · таймер вправи зупинено.";
            return;
        }

        double total = Math.Max(0.1, _challenge.Remaining + _challenge.Elapsed);
        _timeBar.Value = (_challenge.Remaining / total) * 100.0;
        _status.Text = _challenge.Finished
            ? (_challenge.Success ? $"Успіх! {_challenge.Reason}" : $"Невдача: {_challenge.Reason}")
            : $"Залишилось часу: {_challenge.Remaining:0.0} с" +
                (_input is MicroInput.Hold or MicroInput.Memory ? "" : $" · Крок {_challenge.Step}");
        if (!string.IsNullOrEmpty(_failureFeedback))
            _status.Text += $"\n{_failureFeedback}";

        if (_holdProgress is not null && _holdProgressLabel is not null)
        {
            _holdProgress.Value = _challenge.Progress * 100;
            _holdProgressLabel.Text = $"Виконано руху: {_holdProgress.Value:0}%";
        }

        _metricBar.Visible = _metricLabel.Visible = _input == MicroInput.Trace;
        if (_input == MicroInput.Trace)
        {
            _metricBar.Value = _challenge.TraceDwellProgress * 100;
            _metricLabel.Text = $"Утримання на точці: {_metricBar.Value:0}%";
        }

        _board.Text = _input switch
        {
            MicroInput.Hold when _challenge.Finished => _challenge.Success ? "Рух завершено" : "Рух перервано",
            MicroInput.Hold when _challenge.GazeWarning => "Гість ось-ось повернеться. Відпустіть кнопку.",
            MicroInput.Hold when !_challenge.SafeGaze => "Гість дивиться. Зачекайте.",
            MicroInput.Hold => "Гість відвернувся. Утримуйте кнопку.",
            MicroInput.Memory => _challenge.Elapsed < _challenge.ObserveSeconds
                ? "Запам'ятайте порядок:   " + string.Join("   ·   ", _challenge.Sequence.Select(n => n + 1))
                : $"Код ({_challenge.Step}/{_challenge.Sequence.Count})   " + string.Join("   ", Enumerable.Range(0, _challenge.Sequence.Count)
                    .Select(i => i < _challenge.Step ? (_challenge.MemoryAnswer[i] + 1).ToString() : "＿")),
            MicroInput.Track when _challenge.FacesVisible => "Запам'ятайте, де лежить десятка.",
            MicroInput.Track when _challenge.TrackReady => "Оберіть нову позицію десятки.",
            MicroInput.Track => "Стежте за перестановкою карт.",
            MicroInput.Search => SearchPrompt(),
            MicroInput.Trace when _challenge.Finished => _challenge.Success ? "Слід пройдено" : "Слід перервано",
            MicroInput.Trace => "Ведіть фішку по лінії. Затримуйтеся на позначених точках.",
            MicroInput.Timing when _challenge.Finished => _challenge.Success ? "Імпульси точні" : "Імпульси не вдалися",
            MicroInput.Timing => $"{(Math.Abs(_challenge.Position - _challenge.Target) <= _challenge.Window / 2 ? "Подайте імпульс зараз" : "Дочекайтеся мітки в золотому секторі")} · {_challenge.Step}/{_challenge.RequiredHits}",
            _ => ""
        };
    }

    private HBoxContainer BuildGazeLights()
    {
        _gazeLights = new HBoxContainer { Name = "GazeLights", Alignment = BoxContainer.AlignmentMode.Center };
        _gazeLights.AddThemeConstantOverride("separation", 28);
        Texture2D? chipArt = NoirTheme.LoadTexture("res://assets/art/reference/chip-base.svg");
        Texture2D? chipTrim = NoirTheme.LoadTexture("res://assets/art/reference/chip-trim.svg");
        foreach (string caption in new[] { "Тримайте", "Відпустіть", "Зачекайте" })
        {
            var column = new VBoxContainer { CustomMinimumSize = new Vector2(115, 0) };
            var chip = new TextureRect { Texture = chipArt, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(88, 54) };
            var trim = new TextureRect { Texture = chipTrim, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
            trim.SetAnchorsPreset(LayoutPreset.FullRect);
            chip.AddChild(trim);
            _gazeChips.Add(chip);
            column.AddChild(chip);
            Label label = NoirTheme.Body(caption, 17);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            column.AddChild(label);
            _gazeLights.AddChild(column);
        }
        return _gazeLights;
    }

    private void UpdateGazeLights(int active)
    {
        for (int i = 0; i < _gazeChips.Count; i++)
        {
            TextureRect chip = _gazeChips[i];
            Color color = GazeColors[i];
            if (active < 0 || i == active)
                chip.Modulate = color;
            else
                chip.Modulate = new Color(color.R * 0.28f, color.G * 0.28f, color.B * 0.28f);
        }
    }

    private void DrawTiming()
    {
        if (_timingSurface is null || _challenge is null || _paused || _challenge.Finished)
            return;

        const float pad = 12;
        float width = Math.Max(0, _timingSurface.Size.X - 2 * pad);
        float y = _timingSurface.Size.Y / 2 - 9;
        float left = (float)Math.Max(0, _challenge.Target - _challenge.Window / 2);
        float right = (float)Math.Min(1, _challenge.Target + _challenge.Window / 2);
        _timingSurface.DrawRect(new Rect2(pad, y, width, 18), NoirTheme.InkDark);
        _timingSurface.DrawRect(new Rect2(pad + width * left, y, width * (right - left), 18), NoirTheme.Gold);
        float marker = pad + (float)_challenge.Position * width;
        _timingSurface.DrawLine(new Vector2(marker, y - 5), new Vector2(marker, y + 23), Colors.White, 4);
    }

    private string SearchPrompt()
    {
        if (_challenge.Step > 0)
            return "Якою була початкова сума в цьому стосі?";

        string prompt = _challenge.Preview ? "Запам'ятайте ставки." : "Який стос змінився?";
        return prompt + "\n" + string.Join("    ", Enumerable.Range(0, 4).Select(slot => $"Стос {slot + 1}: {_challenge.VisibleAmount(slot)}"));
    }

    private void RenderTrack()
    {
        if (_trackSurface is null || _challenge is null)
            return;

        float step = _trackSurface.Size.X / _trackCards.Count;
        var exchange = _challenge.ActiveExchange;
        float fraction = (float)_challenge.SwapFraction;
        for (int i = 0; i < _trackCards.Count; i++)
        {
            CardView card = _trackCards[i];
            card.SetFace(!_paused && _challenge.FacesVisible ? new Card((CardRank)_challenge.CardAt(i), CardSuit.Spades) : null);
            int next = exchange is { } swap && i == swap.First ? swap.Second
                : exchange is { } other && i == other.Second ? other.First : i;
            float x = Mathf.Lerp(i, next, fraction);
            float y = next == i ? 0 : Mathf.Sin(fraction * Mathf.Pi) * (i < next ? -14 : 14);
            card.Position = new Vector2((x + 0.5f) * step - card.CustomMinimumSize.X / 2, 16 + y);
        }
    }

    private Rect2 TraceBounds()
    {
        Vector2 size = _traceSurface!.Size;
        float aspect = (float)_challenge.Rules.TraceAspect;
        float height = Math.Min(size.Y, size.X / aspect);
        Vector2 boardSize = new(height * aspect, height);
        return new Rect2((size - boardSize) / 2, boardSize);
    }

    private SleightPoint TracePointAt(Vector2 pos)
    {
        Rect2 bounds = TraceBounds();
        Vector2 relative = (pos - bounds.Position) / bounds.Size;
        return new SleightPoint(relative.X, relative.Y);
    }

    private void TraceInput(InputEvent input)
    {
        if (_paused || _traceSurface is null)
            return;

        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click &&
            _challenge.TryGrabTrace(TracePointAt(click.Position)))
        {
            _tracePointer = true;
            _traceSurface.AcceptEvent();
        }
        else if (_tracePointer && input is InputEventMouseMotion motion)
        {
            SleightPoint point = TracePointAt(motion.Position);
            _challenge.SetPointer(point.X, point.Y);
            _traceSurface.AcceptEvent();
        }
        else if (_tracePointer && input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left })
        {
            _tracePointer = false;
            _challenge.ReleaseControls();
            _traceSurface.AcceptEvent();
        }
    }

    private void DrawTrace()
    {
        if (_traceSurface is null || _challenge is null)
            return;

        Rect2 bounds = TraceBounds();
        Vector2 Pixel(SleightPoint point) => bounds.Position + new Vector2((float)point.X, (float)point.Y) * bounds.Size;
        var points = _challenge.TracePoints;
        for (int i = 1; i < points.Count; i++)
            _traceSurface.DrawLine(Pixel(points[i - 1]), Pixel(points[i]), i < _challenge.Step ? NoirTheme.Gold : NoirTheme.Muted, 3, true);

        for (int i = 0; i < points.Count; i++)
        {
            Vector2 position = Pixel(points[i]);
            Color color = i <= _challenge.Step ? NoirTheme.Gold : NoirTheme.Muted;
            _traceSurface.DrawCircle(position, 9, NoirTheme.InkDark, true, -1, true);
            _traceSurface.DrawCircle(position, 9, color, false, 2, true);
            if (i == _challenge.Step && _challenge.Holding)
                _traceSurface.DrawArc(position, 14, -Mathf.Pi / 2, -Mathf.Pi / 2 + (float)_challenge.TraceDwellProgress * Mathf.Tau, 24, color, 3, true);
        }
        _traceSurface.DrawCircle(Pixel(_challenge.Cursor), 8, NoirTheme.Gold, true, -1, true);
    }
}
