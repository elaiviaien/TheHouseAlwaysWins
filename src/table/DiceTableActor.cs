using Godot;
using House.Screens;

namespace House.Table;

public partial class DiceTableActor : Node2D
{
    private readonly Node2D[] _dice = { new(), new() };
    private readonly Sprite2D[] _faces = { new(), new() };
    private readonly AtlasTexture[] _textures = new AtlasTexture[6];
    private readonly Tween?[] _settles = new Tween?[2];
    private Label _targetLabel = null!;
    private Label _houseHelp = null!;
    private Control _aimPresentation = null!;
    private int _rim;
    private bool _aiming;
    private bool _tooStrong;
    private bool _qualified;
    private float _releaseBand;
    private int _first = 1;
    private int _second = 1;
    private float _power;
    private float _idealPower = 0.5f;

    public override void _Ready()
    {
        Texture2D atlas = GD.Load<Texture2D>("res://assets/art/reference/dice-faces.svg");
        for (int face = 0; face < 6; face++)
            _textures[face] = new AtlasTexture { Atlas = atlas, Region = new Rect2(face * 128, 0, 128, 128) };

        for (int die = 0; die < 2; die++)
        {
            _dice[die].Position = new Vector2(die == 0 ? -82 : 82, 0);
            _dice[die].Scale = new Vector2(0.85f, 0.85f);
            _dice[die].AddChild(new Sprite2D { Texture = _textures[0], Position = new Vector2(5, 8), Modulate = new Color("08050b80") });
            _faces[die].Texture = _textures[0];
            _dice[die].AddChild(_faces[die]);
            AddChild(_dice[die]);
        }

        _aimPresentation = new Control { Name = "DiceAim", MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_aimPresentation);
        AddDieLabel("Керований", new Vector2(-160, 57), NoirTheme.Gold);
        AddDieLabel("Випадковий", new Vector2(4, 57), NoirTheme.Cream);
        _targetLabel = NoirTheme.Body("", 16, NoirTheme.Cream);
        _targetLabel.Position = new Vector2(-220, 123);
        _targetLabel.Size = new Vector2(440, 26);
        _targetLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _aimPresentation.AddChild(_targetLabel);

        _targetLabel.Name = "DiceReleaseCue";
        _houseHelp = NoirTheme.Body("", 16, NoirTheme.Muted);
        _houseHelp.Position = new Vector2(-300, 148);
        _houseHelp.Size = new Vector2(600, 24);
        _houseHelp.HorizontalAlignment = HorizontalAlignment.Center;
        _aimPresentation.AddChild(_houseHelp);
        _aimPresentation.Hide();
    }

    public void SetHouseHint(string hint) => _houseHelp.Text = hint;

    private void AddDieLabel(string text, Vector2 position, Color color)
    {
        var label = NoirTheme.Body(text, 16, color);
        label.Position = position;
        label.Size = new Vector2(156, 24);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        _aimPresentation.AddChild(label);
    }

    public void SetAimState(int rim, int targetFace, float power, float idealPower, float releaseBand, bool tooStrong, bool holding, bool qualified)
    {
        _aiming = true;
        _rim = rim;
        _first = Math.Clamp(targetFace, 1, 6);
        _power = Math.Clamp(power, 0f, 1f);
        _idealPower = Math.Clamp(idealPower, 0f, 1f);
        _tooStrong = tooStrong;
        _qualified = qualified;
        _releaseBand = releaseBand;
        _faces[0].Texture = _textures[_first - 1];
        _faces[1].Texture = _textures[Math.Clamp(_second, 1, 6) - 1];
        _aimPresentation.Show();
        bool inZone = Math.Abs(_power - _idealPower) <= _releaseBand;
        _houseHelp.Visible = !qualified;
        _targetLabel.Text = !qualified ? $"Відскок · грань {_first}"
            : tooStrong ? "■  Надто сильно"
            : !holding ? "●  Затисніть кнопку відскоку"
            : inZone ? "●  Відпустіть зараз"
            : _power < _idealPower ? "▲  Тримайте до зеленої зони" : "▲  Відпустіть";
        _targetLabel.AddThemeColorOverride("font_color", tooStrong ? NoirTheme.Danger
            : holding && inZone ? new Color("82e2b0") : NoirTheme.Cream);
        QueueRedraw();
    }

    public void PlayRollResult(int first, int second)
    {
        _first = Math.Clamp(first, 1, 6);
        _second = Math.Clamp(second, 1, 6);
        _aiming = false;
        _aimPresentation.Hide();
        for (int die = 0; die < 2; die++)
        {
            _settles[die]?.Kill();
            Vector2 rest = new(die == 0 ? -82 : 82, 0);
            _dice[die].Position = rest + new Vector2(die == 0 ? -24 : 24, -42);
            _dice[die].Rotation = die == 0 ? -0.45f : 0.45f;
            _faces[die].Texture = _textures[(die == 0 ? _first : _second) - 1];
            var tw = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
            _settles[die] = tw;
            tw.TweenProperty(_dice[die], "position", rest, 0.42);
            tw.TweenProperty(_dice[die], "rotation", die == 0 ? -0.07f : 0.07f, 0.42);
        }
        QueueRedraw();
    }

    public void SetPaused(bool paused)
    {
        foreach (Tween? tween in _settles)
        {
            if (tween is null || !tween.IsValid())
                continue;
            if (paused)
                tween.Pause();
            else
                tween.Play();
        }
    }

    public override void _Draw()
    {
        if (!_aiming)
            return;

        DrawRim(0, new Vector2(-224, 37), new Vector2(-183, -75));
        DrawRim(1, new Vector2(-183, -75), new Vector2(183, -75));
        DrawRim(2, new Vector2(183, -75), new Vector2(224, 37));
        DrawRect(new Rect2(-141, -59, 118, 118), NoirTheme.Gold, false, 2, true);
        if (!_qualified)
            return;
        var bar = new Rect2(-140, 102, 280, 16);
        DrawRect(bar, new Color("12101acc"));
        float left = Math.Max(0, _idealPower - _releaseBand);
        float right = Math.Min(1, _idealPower + _releaseBand);
        DrawRect(new Rect2(bar.Position.X + bar.Size.X * left, bar.Position.Y,
            bar.Size.X * (right - left), bar.Size.Y), new Color("4e9876"));
        float cursorX = bar.Position.X + bar.Size.X * _power;
        DrawLine(new Vector2(cursorX, bar.Position.Y - 5), new Vector2(cursorX, bar.End.Y + 5),
            _tooStrong ? NoirTheme.Danger : Colors.White, 4);
    }

    private void DrawRim(int rim, Vector2 from, Vector2 to) =>
        DrawLine(from, to, rim == _rim ? NoirTheme.Gold : new Color("a78a5277"), rim == _rim ? 7 : 3, true);

    public override void _ExitTree()
    {
        foreach (Tween? tw in _settles)
            tw?.Kill();
    }
}
