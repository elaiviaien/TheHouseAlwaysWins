using System.Text.Json;
using Godot;
using House.Core;
using House.Screens;
using House.Table.Logic;

namespace House.Table;

public partial class CoinFlickOverlay : PanelContainer
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private int _seed;
    private CoinFlickConfig _config = null!;
    private CoinFlick _game = null!;
    private Label _status = null!;
    private Label _score = null!;
    private CheckButton _bankToggle = null!;
    private HSlider _angleSlider = null!;
    private HSlider _powerSlider = null!;
    private Button _shootBtn = null!;
    private Button _selectBtn = null!;
    private Control _boardCanvas = null!;
    private bool _paused;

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
        root.AddChild(_score);
        root.AddChild(_status);

        _boardCanvas = new Control
        {
            CustomMinimumSize = new Vector2(720, 340),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _boardCanvas.Draw += DrawBoard;
        root.AddChild(_boardCanvas);

        var controls = new HBoxContainer();
        controls.AddThemeConstantOverride("separation", 10);

        _selectBtn = NoirTheme.StyleSecondary(new Button { Text = "Інша фішка", CustomMinimumSize = new Vector2(130, 42) }, 14);
        _selectBtn.Pressed += CycleCoin;
        controls.AddChild(_selectBtn);

        _bankToggle = new CheckButton { Text = "Заявити рикошет" };
        controls.AddChild(_bankToggle);

        controls.AddChild(new Label { Text = "Кут:" });
        _angleSlider = new HSlider { MinValue = 0, MaxValue = 6.28, Step = 0.05, Value = 0.2, CustomMinimumSize = new Vector2(160, 28) };
        _angleSlider.ValueChanged += _ => _boardCanvas.QueueRedraw();
        controls.AddChild(_angleSlider);

        controls.AddChild(new Label { Text = "Сила:" });
        _powerSlider = new HSlider { MinValue = 0.1, MaxValue = 1.0, Step = 0.05, Value = 0.55, CustomMinimumSize = new Vector2(130, 28) };
        _powerSlider.ValueChanged += _ => _boardCanvas.QueueRedraw();
        controls.AddChild(_powerSlider);

        _shootBtn = NoirTheme.StylePrimary(new Button { Text = "Запустити фішку", CustomMinimumSize = new Vector2(180, 44) }, 16);
        _shootBtn.Pressed += FireShot;
        controls.AddChild(_shootBtn);
        root.AddChild(controls);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", 10);
        var retry = NoirTheme.StyleSecondary(new Button { Text = "Нова партія", CustomMinimumSize = new Vector2(130, 40) }, 14);
        retry.Pressed += () => { _seed += 11; StartMatch(); };
        var pause = NoirTheme.StyleSecondary(new Button { Text = "Пауза", CustomMinimumSize = new Vector2(110, 40) }, 14);
        pause.Pressed += () => { _paused = !_paused; _game.Paused = _paused; Render(); };
        var back = NoirTheme.StyleSecondary(new Button { Text = "До каталогу", CustomMinimumSize = new Vector2(130, 40) }, 14);
        back.Pressed += () => Closed?.Invoke();
        nav.AddChild(retry);
        nav.AddChild(pause);
        nav.AddChild(back);
        root.AddChild(nav);

        StartMatch();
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
        _paused = false;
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

    private void FireShot()
    {
        if (_paused || _game.State != FlickState.Aiming || _game.Actor != 0)
            return;
        if (_game.Shoot(new FlickShot(_game.Selected, _angleSlider.Value, _powerSlider.Value, _bankToggle.ButtonPressed)))
            SfxRequested?.Invoke("chips");
        Render();
        _boardCanvas.QueueRedraw();
    }

    private void Render()
    {
        _score.Text = $"Рахунок: Ви {_game.PlayerScore} — {_game.OpponentScore} {_game.Opponent.Title} (ціль {_config.TargetScore}) · Стан: {_game.State}";
        _status.Text = _paused ? "Пауза · фізика зупинена." : _game.Reason;
        bool canAim = !_paused && _game.State == FlickState.Aiming && _game.Actor == 0;
        _shootBtn.Disabled = !canAim;
        _selectBtn.Disabled = !_game.CanSelect;
    }

    private void DrawBoard()
    {
        if (_game is null || _config is null)
            return;
        Vector2 size = _boardCanvas.Size;
        float sx = (float)(size.X / _config.Width);
        float sy = (float)(size.Y / _config.Height);
        float scale = Math.Min(sx, sy);
        Vector2 origin = new((size.X - (float)_config.Width * scale) * 0.5f, (size.Y - (float)_config.Height * scale) * 0.5f);

        var boardTex = NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-board-v1.png");
        var cupTex = NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-cup-v1.png");
        var tokenTex = NoirTheme.LoadTexture("res://assets/art/minigames/coin-flick-token-v1.png");

        var boardRect = new Rect2(origin, new Vector2((float)_config.Width * scale, (float)_config.Height * scale));
        if (boardTex is not null)
            _boardCanvas.DrawTextureRect(boardTex, boardRect, false);
        else
            _boardCanvas.DrawRect(boardRect, new Color(0.05f, 0.16f, 0.11f, 1f));

        foreach (FlickCup cup in _game.Cups)
        {
            Vector2 pos = origin + new Vector2((float)cup.Center.X, (float)cup.Center.Y) * scale;
            float r = (float)cup.Radius * scale;
            if (cupTex is not null)
                _boardCanvas.DrawTextureRect(cupTex, new Rect2(pos - new Vector2(r, r), new Vector2(r * 2, r * 2)), false);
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
            if (tokenTex is not null)
                _boardCanvas.DrawTextureRect(tokenTex, new Rect2(pos - new Vector2(r, r), new Vector2(r * 2, r * 2)), false, selected ? new Color("ffe184") : Colors.White);
            else
                _boardCanvas.DrawCircle(pos, r, selected ? NoirTheme.Gold : new Color(0.85f, 0.85f, 0.82f, 1f));
            if (selected)
                _boardCanvas.DrawArc(pos, r + 3, 0, Mathf.Tau, 28, NoirTheme.Gold, 2f, true);

            if (selected && _game.State == FlickState.Aiming)
            {
                Vector2 dir = new((float)Math.Cos(_angleSlider.Value), (float)Math.Sin(_angleSlider.Value));
                float len = (float)(_powerSlider.Value * 110.0) * scale;
                _boardCanvas.DrawLine(pos, pos + dir * len, NoirTheme.Gold, 2.5f);
            }
        }
    }
}
