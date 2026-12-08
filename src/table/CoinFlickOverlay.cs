using System.Text.Json;
using Godot;
using House.Core;
using House.Screens;
using House.Table.Logic;

namespace House.Table;

public partial class CoinFlickOverlay : PanelContainer
{
    private const float AimLength = 110f;
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private int _seed;
    private CoinFlickConfig _config = null!;
    private CoinFlick _game = null!;
    private Label _status = null!;
    private Label _score = null!;
    private Label _aimHelp = null!;
    private CheckButton _bankToggle = null!;
    private HSlider _angleSlider = null!;
    private HSlider _powerSlider = null!;
    private Button _shootBtn = null!;
    private Button _selectBtn = null!;
    private Control _boardCanvas = null!;
    private Button _pauseButton = null!;
    private Button _readyButton = null!;
    private Button _retryButton = null!;
    private Button _returnButton = null!;
    private readonly TrickExercise? _trick;
    private string? _failureFeedback;
    private HBoxContainer _controls = null!;
    private Texture2D? _boardTexture;
    private Texture2D? _cupTexture;
    private Texture2D? _coinTexture;
    private FlickPoint? _dragOrigin;
    private Vector2 _pull;
    private bool _paused;

    private bool CanAim => !_paused && _game is { State: FlickState.Aiming, Actor: 0 };

    public event Action? Closed;
    public event Action<string>? SfxRequested;
    public bool? Result => _game?.State switch
    {
        FlickState.Won => true,
        FlickState.Lost or FlickState.Draw => false,
        _ => null
    };

    private readonly string _backText;

    public CoinFlickOverlay(int seed = 41, string backText = "До каталогу", TrickExercise? trick = null)
    {
        _backText = backText;
        _trick = trick;
        _seed = seed;
    }

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        NoirTheme.AddBackdrop(this, 0.24f);
        var center = new CenterContainer();
        AddChild(center);
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(1148, 0) };
        frame.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101af7"), 26));
        center.AddChild(frame);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 18);
        frame.AddChild(root);
        string title = _trick is null ? "Фішки на сукні" : $"Фішки на сукні · {_trick.Title}";
        root.AddChild(NoirTheme.Heading(title, 32));

        var content = new HBoxContainer();
        content.AddThemeConstantOverride("separation", 24);
        root.AddChild(content);
        var sidebar = new VBoxContainer { CustomMinimumSize = new Vector2(298, 0) };
        sidebar.AddThemeConstantOverride("separation", 14);
        _score = NoirTheme.Heading("", 20);
        _status = NoirTheme.Body("", 17, NoirTheme.Cream);
        _aimHelp = NoirTheme.Body("", 16, NoirTheme.Muted);
        sidebar.AddChild(_score);
        sidebar.AddChild(new HSeparator());
        sidebar.AddChild(_status);
        sidebar.AddChild(_aimHelp);

        _boardTexture = NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-board-v1.png");
        // PNGs include transparent margins. Fit the art itself to the shot and cup hit areas.
        if (NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-cup-v1.png") is { } cup)
            _cupTexture = new AtlasTexture { Atlas = cup, Region = new Rect2(240, 200, 808, 808), FilterClip = true };
        if (NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-token-v1.png") is { } token)
            _coinTexture = new AtlasTexture { Atlas = token, Region = new Rect2(325, 300, 616, 616), FilterClip = true };
        _boardCanvas = new Control
        {
            Name = "FlickBoard",
            CustomMinimumSize = new Vector2(774, 430),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _boardCanvas.Draw += DrawBoard;
        _boardCanvas.GuiInput += HandleBoardInput;
        _boardCanvas.Resized += _boardCanvas.QueueRedraw;
        content.AddChild(_boardCanvas);
        content.AddChild(sidebar);

        var controls = _controls = new HBoxContainer();
        controls.AddThemeConstantOverride("separation", 10);

        _selectBtn = NoirTheme.StyleSecondary(new Button { Text = "Інша фішка", CustomMinimumSize = new Vector2(130, 42) }, 14);
        _selectBtn.Pressed += CycleCoin;
        controls.AddChild(_selectBtn);

        _bankToggle = new CheckButton { Text = "Заявити рикошет" };
        controls.AddChild(_bankToggle);

        controls.AddChild(new Label { Text = "Кут:" });
        _angleSlider = new HSlider { MinValue = 0, MaxValue = Math.Tau, Step = 0.01, Value = 0.2, CustomMinimumSize = new Vector2(160, 28) };
        _angleSlider.ValueChanged += _ => _boardCanvas.QueueRedraw();
        controls.AddChild(_angleSlider);

        controls.AddChild(new Label { Text = "Сила:" });
        _powerSlider = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.01, Value = 0.55, CustomMinimumSize = new Vector2(130, 28) };
        _powerSlider.ValueChanged += _ => _boardCanvas.QueueRedraw();
        controls.AddChild(_powerSlider);

        _shootBtn = NoirTheme.StylePrimary(new Button { Text = "Запустити фішку", CustomMinimumSize = new Vector2(180, 44) }, 16);
        _shootBtn.Pressed += FireShot;
        controls.AddChild(_shootBtn);
        var controlSlot = new MarginContainer { CustomMinimumSize = new Vector2(0, 44) };
        controlSlot.AddChild(controls);
        root.AddChild(controlSlot);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", 10);
        nav.Alignment = BoxContainer.AlignmentMode.End;
        var retry = _retryButton = NoirTheme.StyleSecondary(new Button { Text = "Нова партія", CustomMinimumSize = new Vector2(130, 40) }, 14);
        retry.Pressed += () => { _seed += 11; ShowInstructions(); };
        _readyButton = NoirTheme.StylePrimary(new Button { Text = "Почати партію", CustomMinimumSize = new Vector2(166, 44) });
        _readyButton.Pressed += StartMatch;
        nav.AddChild(_readyButton);
        _pauseButton = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(130, 40) }, 14);
        _pauseButton.Pressed += TogglePause;
        _returnButton = NoirTheme.StyleSecondary(new Button
        {
            Text = _trick?.ExitText(null) ?? _backText, CustomMinimumSize = new Vector2(130, 40)
        }, 14);
        _returnButton.Pressed += () => Closed?.Invoke();
        nav.AddChild(retry);
        nav.AddChild(_pauseButton);
        nav.AddChild(_returnButton);
        root.AddChild(nav);

        _config = JsonSerializer.Deserialize<CoinFlickConfig>(
            Godot.FileAccess.GetFileAsString("res://src/table/config/coin-flick.json"), JsonOpts)!;
        if (_trick is not null)
            _config = _config with { TargetScore = 1, MaximumShots = 1 };
        ShowInstructions();
    }

    private void ShowInstructions()
    {
        _dragOrigin = null;
        _pull = Vector2.Zero;
        _game = new CoinFlick(_config, new SeededRandom(_seed));
        _paused = false;
        _failureFeedback = null;
        _readyButton.Show();
        _retryButton.Hide();
        _pauseButton.Hide();
        _controls.Hide();
        _score.Text = _trick is null ? $"Ціль партії: {_config.TargetScore} очок" : "Один чистий удар";
        _status.Text = "Влучіть рівно в одну іншу фішку, не скинувши жодної зі столу. Потягніть фішку назад, прицільтесь і відпустіть.";
        _aimHelp.Text = "Можна також задати кут і силу повзунками. Якщо цілитеся від борта, заявіть рикошет до удару.";
        _boardCanvas.QueueRedraw();
        _readyButton.GrabFocus();
    }

    public override void _Process(double delta)
    {
        if (_game is null || _paused)
            return;
        if (_game.State is FlickState.Rolling or FlickState.OpponentThinking)
        {
            _game.Tick(delta);
            Render();
            _boardCanvas.QueueRedraw();
        }
    }

    private void StartMatch()
    {
        if (!_game.Start())
            return;
        _powerSlider.MinValue = _config.MinimumPower;
        _paused = false;
        _readyButton.Hide();
        _retryButton.Visible = _trick is null;
        _pauseButton.Show();
        _controls.Show();
        CancelDrag();
        _selectBtn.GrabFocus();
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _game.Paused = _paused;
        CancelDrag();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut && _dragOrigin is not null)
            CancelDrag();
    }

    public override void _Input(InputEvent input)
    {
        if (_game is not null && _game.State != FlickState.Preparing && (_trick is null || Result is null) &&
            input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false })
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
        }
    }

    private void HandleBoardInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click)
        {
            BeginDrag(click.Position);
            return;
        }
        if (_dragOrigin is not { } origin || input is not InputEventMouse mouse)
            return;

        if (mouse is not InputEventMouseMotion && mouse is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
            return;

        var (board, scale) = GetBoardGeometry();
        _pull = new Vector2((float)origin.X, (float)origin.Y) - (mouse.Position - board.Position) / scale;
        _boardCanvas.AcceptEvent();
        if (mouse is InputEventMouseMotion)
        {
            Render();
            _boardCanvas.QueueRedraw();
            return;
        }

        Vector2 shot = _pull;
        CancelDrag();
        if (shot.Length() < AimLength * _config.MinimumPower || !CanAim)
            return;

        double angle = Mathf.PosMod(shot.Angle(), Mathf.Tau);
        double power = Math.Min(1, shot.Length() / AimLength);
        _angleSlider.Value = angle;
        _powerSlider.Value = power;
        FireShot(angle, power);
    }

    private void BeginDrag(Vector2 position)
    {
        if (!CanAim)
            return;

        var (board, scale) = GetBoardGeometry();
        FlickCoin? closest = null;
        float nearest = Math.Max(14f, (float)_config.Radius * scale);
        foreach (FlickCoin coin in _game.Coins)
        {
            if (!coin.Available || (!_game.CanSelect && coin.Id != _game.Selected))
                continue;
            Vector2 center = board.Position + new Vector2((float)coin.Position.X, (float)coin.Position.Y) * scale;
            float distance = center.DistanceTo(position);
            if (distance < nearest)
            {
                nearest = distance;
                closest = coin;
            }
        }

        if (closest is null)
            return;

        _game.Select(closest.Id);
        Vector2 point = (position - board.Position) / scale;
        _dragOrigin = new FlickPoint(point.X, point.Y);
        _pull = Vector2.Zero;
        _boardCanvas.AcceptEvent();
        Render();
        _boardCanvas.QueueRedraw();
    }

    private void CancelDrag()
    {
        _dragOrigin = null;
        _pull = Vector2.Zero;
        Render();
        _boardCanvas.QueueRedraw();
    }

    private void CycleCoin()
    {
        if (!_game.CanSelect)
            return;
        var available = _game.Coins.Where(c => c.Available).Select(c => c.Id).ToList();
        if (available.Count == 0)
            return;
        int nextIdx = (available.IndexOf(_game.Selected) + 1) % available.Count;
        _game.Select(available[nextIdx]);
        _boardCanvas.QueueRedraw();
    }

    private void FireShot() => FireShot(_angleSlider.Value, _powerSlider.Value);

    private void FireShot(double angle, double power)
    {
        if (!CanAim)
            return;
        if (_game.Shoot(new FlickShot(_game.Selected, angle, power, _bankToggle.ButtonPressed)))
            SfxRequested?.Invoke("chips");
        Render();
        _boardCanvas.QueueRedraw();
    }

    private void Render()
    {
        string turn = _game.State switch
        {
            FlickState.Rolling => "Фішка рухається",
            FlickState.OpponentThinking => "Хід суперника",
            FlickState.Aiming => "Ваш хід",
            _ => "Партію завершено"
        };
        _score.Text = $"Рахунок: Ви {_game.PlayerScore} · {_game.Opponent.Title} {_game.OpponentScore} (ціль {_config.TargetScore}) · {turn}";
        _status.Text = _paused ? "Пауза · фізика зупинена." : _game.Reason;
        if (_trick is not null && Result is bool passed)
        {
            _pauseButton.Hide();
            if (_returnButton.Text != _trick.ExitText(passed))
            {
                _returnButton.Text = _trick.ExitText(passed);
                _returnButton.GrabFocus();
            }
            _status.Text = passed ? "Чисте влучання. Трюк готовий." : "Чистого влучання немає.";
            if (!passed)
            {
                _failureFeedback ??= _trick.RecordFailure(false);
                _status.Text += $" {_failureFeedback}";
            }
        }
        _aimHelp.Text = CanAim ? "Потягніть фішку назад і відпустіть. Або задайте кут і силу повзунками." : "";
        _pauseButton.Text = _paused ? "Продовжити" : "Пауза";
        _shootBtn.Disabled = !CanAim || _dragOrigin is not null;
        _selectBtn.Disabled = !_game.CanSelect || _dragOrigin is not null;
        _angleSlider.Editable = _powerSlider.Editable = CanAim && _dragOrigin is null;
        _bankToggle.Disabled = !CanAim || _dragOrigin is not null;
    }

    private (Rect2 Board, float Scale) GetBoardGeometry()
    {
        Vector2 native = new((float)_config.Width, (float)_config.Height);
        Vector2 size = _boardCanvas.Size;
        float scale = Math.Min(size.X / native.X, size.Y / native.Y);
        Vector2 drawn = native * scale;
        return (new Rect2((size - drawn) / 2, drawn), scale);
    }

    private void DrawBoard()
    {
        if (_game is null || _config is null)
            return;
        var (boardRect, scale) = GetBoardGeometry();
        Vector2 origin = boardRect.Position;
        if (_boardTexture is not null)
            _boardCanvas.DrawTextureRect(_boardTexture, boardRect, false);
        else
            _boardCanvas.DrawRect(boardRect, new Color(0.05f, 0.16f, 0.11f, 1f));

        foreach (FlickCup cup in _game.Cups)
        {
            Vector2 pos = origin + new Vector2((float)cup.Center.X, (float)cup.Center.Y) * scale;
            float r = (float)cup.Radius * scale;
            if (_cupTexture is not null)
                _boardCanvas.DrawTextureRect(_cupTexture, new Rect2(pos - new Vector2(r, r), new Vector2(r * 2, r * 2)), false);
            else
                _boardCanvas.DrawCircle(pos, r, new Color(0.25f, 0.22f, 0.16f, 1f));
        }

        foreach (FlickCoin coin in _game.Coins)
        {
            if (!coin.Available)
                continue;
            Vector2 pos = origin + new Vector2((float)coin.Position.X, (float)coin.Position.Y) * scale;
            float r = (float)_config.Radius * scale;
            bool selected = _game.State != FlickState.Preparing && coin.Id == _game.Selected && _game.Actor == 0;
            if (_coinTexture is not null)
                _boardCanvas.DrawTextureRect(_coinTexture, new Rect2(pos - new Vector2(r, r), new Vector2(r * 2, r * 2)), false, selected ? new Color("ffe184") : Colors.White);
            else
                _boardCanvas.DrawCircle(pos, r, selected ? NoirTheme.Gold : new Color(0.85f, 0.85f, 0.82f, 1f));
            if (selected)
                _boardCanvas.DrawArc(pos, r + 3, 0, Mathf.Tau, 28, NoirTheme.Gold, 2f, true);

            if (selected && CanAim)
            {
                Vector2 aim = _dragOrigin is null
                    ? Vector2.FromAngle((float)_angleSlider.Value) * (float)_powerSlider.Value * AimLength
                    : _pull.LimitLength(AimLength);
                if (!aim.IsZeroApprox())
                {
                    Vector2 tip = pos + aim * scale;
                    Vector2 arrow = aim.Normalized() * 9;
                    _boardCanvas.DrawLine(pos, tip, NoirTheme.Gold, 2.5f, true);
                    _boardCanvas.DrawLine(tip, tip - arrow.Rotated(0.5f), NoirTheme.Gold, 2.5f, true);
                    _boardCanvas.DrawLine(tip, tip - arrow.Rotated(-0.5f), NoirTheme.Gold, 2.5f, true);
                }
            }
        }
    }
}
