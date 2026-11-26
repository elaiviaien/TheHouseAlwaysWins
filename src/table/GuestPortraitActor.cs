using Godot;

namespace House.Table;

public partial class GuestPortraitActor : Node2D
{
    public int Seat { get; set; }
    private Sprite2D _head = null!;
    private AtlasTexture[] _expressions = Array.Empty<AtlasTexture>();
    private int _mood = -1;
    private double _idleClock;
    private bool _paused;
    private Tween? _reaction;

    public override void _Ready()
    {
        _head = new Sprite2D { Scale = new Vector2(0.36f, 0.36f) };
        AddChild(_head);

        string[] files = { "clients-noir-v1", "clients-watching-v1", "clients-alarmed-v1" };
        _expressions = files.Select(file =>
        {
            Texture2D tex = GD.Load<Texture2D>($"res://assets/art/reference/{file}.png");
            int idx = Math.Clamp(Seat, 0, 2);
            return new AtlasTexture { Atlas = tex, Region = new Rect2(idx * 724, 0, 724, 440) };
        }).ToArray();

        _idleClock = Seat * 1.4;
        SetMood(0);
    }

    public void SetMood(int mood)
    {
        int clamped = Math.Clamp(mood, 0, 2);
        if (_mood == clamped || _expressions.Length == 0)
            return;
        _mood = clamped;
        _head.Texture = _expressions[_mood];
        _reaction?.Kill();
        _reaction = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _reaction.TweenProperty(_head, "scale", _mood == 2 ? new Vector2(0.385f, 0.385f) : new Vector2(0.36f, 0.36f), 0.22);
        _reaction.TweenProperty(_head, "rotation", _mood == 0 ? 0f : (_mood == 1 ? -0.03f : 0.04f), 0.22);
    }

    public void SetPaused(bool paused) => _paused = paused;

    public override void _Process(double delta)
    {
        if (_paused || _head is null)
            return;
        _idleClock += delta * 1.65;
        _head.Position = new Vector2(0, (float)Math.Sin(_idleClock) * 3.5f);
    }

    public override void _ExitTree() => _reaction?.Kill();
}
