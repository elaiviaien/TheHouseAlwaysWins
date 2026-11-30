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

    public CoinFlickOverlay(int seed = 41)
    {
        _seed = seed;
    }

    public override void _Ready()
    {
        NoirTheme.StyleFullScreen(this, 22);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        AddChild(root);

        root.AddChild(NoirTheme.Heading("Фішки на сукні", 24));
        _score = NoirTheme.Body("", 16, NoirTheme.Gold);
        _status = NoirTheme.Body("", 15, NoirTheme.Muted);
        _aimHelp = NoirTheme.Body("", 15, NoirTheme.Cream);
        _aimHelp.CustomMinimumSize = new Vector2(0, 22);
        root.AddChild(_score);
        root.AddChild(_status);
        root.AddChild(_aimHelp);

        _boardTexture = NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-board-v1.png");
        _cupTexture = NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-cup-v1.png");
        _coinTexture = NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-token-v1.png");
        _boardCanvas = new Control
        {
            Name = "FlickBoard",
            CustomMinimumSize = new Vector2(720, 340),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _boardCanvas.Draw += DrawBoard;
        _boardCanvas.GuiInput += HandleBoardInput;
        _boardCanvas.Resized += _boardCanvas.QueueRedraw;
        root.AddChild(_boardCanvas);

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
        root.AddChild(controls);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", 10);
        var retry = _retryButton = NoirTheme.StyleSecondary(new Button { Text = "Нова партія", CustomMinimumSize = new Vector2(130, 40) }, 14);
        retry.Pressed += () => { _seed += 11; ShowInstructions(); };
        _readyButton = NoirTheme.StylePrimary(new Button { Text = "Готовий", CustomMinimumSize = new Vector2(130, 44) });
        _readyButton.Pressed += StartMatch;
        nav.AddChild(_readyButton);
        _pauseButton = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(130, 40) }, 14);
        _pauseButton.Pressed += TogglePause;
        var back = NoirTheme.StyleSecondary(new Button { Text = "До каталогу", CustomMinimumSize = new Vector2(130, 40) }, 14);
        back.Pressed += () => Closed?.Invoke();
        nav.AddChild(retry);
        nav.AddChild(_pauseButton);
        nav.AddChild(back);
        root.AddChild(nav);

        ShowInstructions();
    }

    private void ShowInstructions()
    {
        _dragOrigin = null;
        _pull = Vector2.Zero;
        _game = null!;
        _readyButton.Show();
        _retryButton.Hide();
        _pauseButton.Hide();
        _controls.Hide();
        _score.Text = "";
        _status.Text = "Виберіть фішку. Потягніть її назад і відпустіть, щоб спрямувати в лунку.";
        _aimHelp.Text = "Можна також обрати кут і силу повзунками. Рикошет потрібно заявити перед ударом.";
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
        _config = JsonSerializer.Deserialize<CoinFlickConfig>(
            Godot.FileAccess.GetFileAsString("res://src/table/config/coin-flick.json"), JsonOpts)!;
        _game = new CoinFlick(_config, new SeededRandom(_seed));
        _game.Start();
        _powerSlider.MinValue = _config.MinimumPower;
        _paused = false;
        _readyButton.Hide();
        _retryButton.Show();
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
        if (_game is not null && input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false })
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
            bool selected = coin.Id == _game.Selected && _game.Actor == 0;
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
