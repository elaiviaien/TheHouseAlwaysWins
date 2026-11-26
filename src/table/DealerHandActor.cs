using Godot;

namespace House.Table;

public partial class DealerHandActor : Node2D
{
    private Sprite2D _sprite = null!;
    private Tween? _motion;
    private Vector2 _restPos = new(640, 625);

    public override void _Ready()
    {
        _sprite = new Sprite2D
        {
            Texture = GD.Load<Texture2D>("res://assets/art/reference/hands-noir-v1.png"),
            Scale = new Vector2(0.38f, 0.38f),
            Modulate = new Color(1, 1, 1, 0f)
        };
        Position = _restPos;
        AddChild(_sprite);
    }

    public void PlayDeal(Vector2 target)
    {
        _motion?.Kill();
        Position = _restPos + new Vector2(0, 35);
        _sprite.Rotation = -0.06f;
        _sprite.Modulate = new Color(1, 1, 1, 0.2f);
        _motion = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _motion.TweenProperty(_sprite, "modulate:a", 0.92f, 0.12);
        _motion.Parallel().TweenProperty(this, "position", _restPos.Lerp(target, 0.42f), 0.2);
        _motion.Parallel().TweenProperty(_sprite, "rotation", 0.05f, 0.2);
        _motion.TweenProperty(this, "position", _restPos + new Vector2(0, 30), 0.22);
        _motion.Parallel().TweenProperty(_sprite, "modulate:a", 0f, 0.22);
    }

    public void PlayPeek()
    {
        _motion?.Kill();
        Position = _restPos + new Vector2(-24, 30);
        _sprite.Rotation = -0.14f;
        _sprite.Modulate = new Color(1, 1, 1, 0.25f);
        _motion = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _motion.TweenProperty(_sprite, "modulate:a", 0.95f, 0.14);
        _motion.Parallel().TweenProperty(this, "position", _restPos + new Vector2(-10, -18), 0.22);
        _motion.Parallel().TweenProperty(_sprite, "rotation", -0.02f, 0.22);
        _motion.TweenInterval(0.18);
        _motion.TweenProperty(_sprite, "modulate:a", 0f, 0.2);
    }

    public void PlaySwap()
    {
        _motion?.Kill();
        Position = _restPos + new Vector2(-40, 10);
        _sprite.Rotation = -0.1f;
        _sprite.Modulate = new Color(1, 1, 1, 0.4f);
        _motion = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _motion.TweenProperty(_sprite, "modulate:a", 1f, 0.1);
        _motion.Parallel().TweenProperty(this, "position", _restPos + new Vector2(65, -24), 0.24);
        _motion.Parallel().TweenProperty(_sprite, "rotation", 0.12f, 0.24);
        _motion.TweenProperty(this, "position", _restPos + new Vector2(10, 28), 0.2);
        _motion.Parallel().TweenProperty(_sprite, "modulate:a", 0f, 0.2);
    }

    public override void _ExitTree() => _motion?.Kill();
}
