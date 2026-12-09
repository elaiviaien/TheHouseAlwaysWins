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
    private Label _rulesLabel = null!;
    private Label _aimHelp = null!;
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
    private int _lastResolvedShot;

    private bool CanAim => !_paused && _game is { State: FlickState.Aiming, Actor: 0 };

    public event Action? Closed;
    public event Action<string>? SfxRequested;
    internal CoinFlick Game => _game;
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
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(1180, 0) };
        frame.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101af7"), 24));
        center.AddChild(frame);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 14);
        frame.AddChild(root);
        string title = _trick is null ? "Фішки на сукні" : $"Фішки на сукні · {_trick.Title}";
        root.AddChild(NoirTheme.Heading(title, 30));

        var content = new HBoxContainer();
        content.AddThemeConstantOverride("separation", 22);
        root.AddChild(content);
        var sidebar = new VBoxContainer { CustomMinimumSize = new Vector2(334, 0) };
        sidebar.AddThemeConstantOverride("separation", 10);
        _score = NoirTheme.Heading("", 19);
        var rulesPanel = new PanelContainer();
        rulesPanel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("0d1613e8"), 12, new Color("6b5630cc")));
        _rulesLabel = NoirTheme.Body("", 14, NoirTheme.Cream);
        rulesPanel.AddChild(_rulesLabel);
        _status = NoirTheme.Body("", 16, NoirTheme.Cream);
        _aimHelp = NoirTheme.Body("", 15, NoirTheme.Gold);
        sidebar.AddChild(_score);
        sidebar.AddChild(rulesPanel);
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
        controls.AddThemeConstantOverride("separation", 12);

        _selectBtn = NoirTheme.StyleSecondary(new Button { Text = "Інша фішка", CustomMinimumSize = new Vector2(140, 42) }, 14);
        _selectBtn.Pressed += CycleCoin;
        controls.AddChild(_selectBtn);

        var dragNote = NoirTheme.Body("Затисніть фішку на сукні, відтягніть назад і відпустіть — рикошет від склянки автоматично дає бонус.", 15, NoirTheme.Muted);
        dragNote.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        dragNote.VerticalAlignment = VerticalAlignment.Center;
        controls.AddChild(dragNote);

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
            _config = _config.ForTrick();
        _rulesLabel.Text = BuildRulesText();
        ShowInstructions();
    }

    private string BuildRulesText()
    {
        int bonus = _config.BankScore - _config.HitScore;
        return $"Круп'є (Ви) виграє: першим набирає {_config.TargetScore} оч. (або веде, коли фішки/удари закінчаться).\n" +
            $"Гість виграє: першим набирає {_config.TargetScore} оч. (або веде наприкінці; нічия не зараховується).\n\n" +
            $"• Влучити рівно в 1 фішку: +{_config.HitScore} оч. (до {_config.MaximumRunHits} ударів поспіль).\n" +
            $"• Рикошет від склянки перед влучанням: +{_config.BankScore} оч. (бонус +{bonus}).\n" +
            $"• Промах або удар у 2+ фішки: 0 оч., хід переходить гостю.\n" +
            $"• Фішка впала за край: +{_config.FoulPenalty} оч. супернику і передача ходу.";
    }

    private void ShowInstructions()
    {
        _dragOrigin = null;
        _pull = Vector2.Zero;
        _game = new CoinFlick(_config, new SeededRandom(_seed));
        _lastResolvedShot = 0;
        _paused = false;
        _failureFeedback = null;
        _readyButton.Show();
        _retryButton.Hide();
        _pauseButton.Hide();
        _controls.Hide();
        _score.Text = $"Дуель до {_config.TargetScore} очок · Ви проти гостя";
        _status.Text = "Натисніть «Почати партію». Потягніть будь-яку фішку назад, щоб задати напрямок і силу, та відпустіть.";
        _aimHelp.Text = $"Порада: відбийте ударну фішку від склянки перед ціллю — отримаєте бонус +{_config.BankScore} оч. замість +{_config.HitScore}.";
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
            if (_game.Last is { } last && last.Shot != _lastResolvedShot)
            {
                _lastResolvedShot = last.Shot;
                if (last.BankBeforeHit && last.Awarded > _config.HitScore)
                    SfxRequested?.Invoke("success");
                else if (last.Fallen.Count > 0)
                    SfxRequested?.Invoke("warning");
            }
            Render();
            _boardCanvas.QueueRedraw();
        }
    }

    private void StartMatch()
    {
        if (!_game.Start())
            return;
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
        FireShot(angle, power);
    }

    private void BeginDrag(Vector2 position)
    {
        if (!CanAim)
            return;

        var (board, scale) = GetBoardGeometry();
        FlickCoin? closest = null;
        float nearest = Math.Max(22f, (float)_config.Radius * scale * 2f);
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

    private void FireShot(double angle, double power)
    {
        if (!CanAim)
            return;
        if (_game.Shoot(new FlickShot(_game.Selected, angle, power, BankCall: false)))
            SfxRequested?.Invoke("chips");
        Render();
        _boardCanvas.QueueRedraw();
    }

    private void Render()
    {
        string turn = _game.State switch
        {
            FlickState.Rolling => "Фішка рухається",
            FlickState.OpponentThinking => "Хід гостя",
            FlickState.Aiming => "Ваш хід",
            _ => "Партію завершено"
        };
        _score.Text = $"Ви (круп'є) {_game.PlayerScore} : {_game.OpponentScore} {_game.Opponent.Title} (до {_config.TargetScore}) · {turn}";
        _status.Text = _paused ? "Пауза · фізика зупинена." : _game.Reason;
        if (_trick is not null && Result is bool passed)
        {
            _pauseButton.Hide();
            if (_returnButton.Text != _trick.ExitText(passed))
            {
                _returnButton.Text = _trick.ExitText(passed);
                _returnButton.GrabFocus();
            }
            _status.Text = passed
                ? $"Ви (круп'є) перемогли {_game.PlayerScore}:{_game.OpponentScore}. Трюк готовий."
                : $"{_game.Reason} Трюк не вдався.";
            if (!passed)
            {
                _failureFeedback ??= _trick.RecordFailure(false);
                _status.Text += $" {_failureFeedback}";
            }
        }

        if (_dragOrigin is not null && CanAim)
        {
            int powerPct = (int)Math.Round(Math.Min(1, _pull.Length() / AimLength) * 100);
            _aimHelp.Text = _pull.Length() < AimLength * _config.MinimumPower
                ? "Відтягніть трохи далі, щоб запустити фішку."
                : $"Сила удару: {powerPct}% · відпустіть, щоб вдарити.";
        }
        else
        {
            _aimHelp.Text = CanAim
                ? (_game.Chain
                    ? "Серія триває: потягніть підсвічену фішку назад і відпустіть."
                    : "Натисніть на будь-яку фішку, відтягніть назад і відпустіть.")
                : "";
        }

        _pauseButton.Text = _paused ? "Продовжити" : "Пауза";
        _selectBtn.Disabled = !_game.CanSelect || _dragOrigin is not null;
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

        Font font = ThemeDB.FallbackFont;
        foreach (FlickCup cup in _game.Cups)
        {
            Vector2 pos = origin + new Vector2((float)cup.Center.X, (float)cup.Center.Y) * scale;
            float r = (float)cup.Radius * scale;
            if (_cupTexture is not null)
                _boardCanvas.DrawTextureRect(_cupTexture, new Rect2(pos - new Vector2(r, r), new Vector2(r * 2, r * 2)), false);
            else
                _boardCanvas.DrawCircle(pos, r, new Color(0.25f, 0.22f, 0.16f, 1f));
            _boardCanvas.DrawArc(pos, r + 2, 0, Mathf.Tau, 32, new Color("d9a441bb"), 2f, true);
            string badge = $"+{_config.BankScore}";
            _boardCanvas.DrawString(font, pos + new Vector2(-10, 5), badge, HorizontalAlignment.Center, 22, 13, NoirTheme.Gold);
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

            if (selected && CanAim && _dragOrigin is not null)
            {
                Vector2 aim = _pull.LimitLength(AimLength);
                if (!aim.IsZeroApprox())
                {
                    Vector2 tail = pos - aim * scale;
                    _boardCanvas.DrawLine(pos, tail, new Color("efe6d055"), 1.5f, true);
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
