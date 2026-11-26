using Godot;

namespace House.Table;

public partial class DiceTableActor : Node2D
{
    private readonly Node2D[] _dice = { new(), new() };
    private readonly Sprite2D[] _faces = { new(), new() };
    private readonly AtlasTexture[] _textures = new AtlasTexture[6];
    private readonly Tween?[] _settles = new Tween?[2];
    private double _clock;
    private bool _rolling;
    private bool _paused;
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
    }

    public void SetAimState(int targetFace, float power, float idealPower, bool paused)
    {
        _first = Math.Clamp(targetFace, 1, 6);
        _power = Math.Clamp(power, 0f, 1f);
        _idealPower = Math.Clamp(idealPower, 0f, 1f);
        _paused = paused;
        if (!_rolling)
        {
            _faces[0].Texture = _textures[_first - 1];
            _faces[1].Texture = _textures[Math.Clamp(_second, 1, 6) - 1];
        }
        QueueRedraw();
    }

    public void PlayRollResult(int first, int second)
    {
        _first = Math.Clamp(first, 1, 6);
        _second = Math.Clamp(second, 1, 6);
        _rolling = false;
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

    public override void _Process(double delta)
    {
        if (_paused || !_rolling)
            return;
        _clock += delta * 14.0;
        _faces[0].Texture = _textures[(int)_clock % 6];
        _faces[1].Texture = _textures[((int)_clock + 3) % 6];
    }

    public override void _Draw()
    {
        // Power gauge under the dice with ideal mark
        var bar = new Rect2(-140, 82, 280, 14);
        DrawRect(bar, new Color("12101acc"));
        DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * _power, bar.Size.Y)),
            _power > 0.88f ? new Color("e05246") : new Color("d9a441"));
        float idealX = bar.Position.X + bar.Size.X * _idealPower;
        DrawLine(new Vector2(idealX, bar.Position.Y - 6), new Vector2(idealX, bar.End.Y + 6), Colors.White, 3);
    }

    public override void _ExitTree()
    {
        foreach (Tween? tw in _settles)
            tw?.Kill();
    }
}
