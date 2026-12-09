using Godot;

namespace House.Table;

public partial class DealerHandActor : Node2D
{
    private Sprite2D _left = null!;
    private Sprite2D _right = null!;
    private Tween? _motion;

    public override void _Ready()
    {
        Texture2D atlas = GD.Load<Texture2D>("res://assets/art/reference/hands-noir-v1.png");
        _left = MakeHand("DeckHand", atlas, new Rect2(20, 136, 690, 568), new Vector2(513, 112));
        _right = MakeHand("DealingHand", atlas, new Rect2(850, 150, 550, 550), new Vector2(73, 98));
        AddChild(_left);
        AddChild(_right);
        ResetMotion();
    }

    private static Sprite2D MakeHand(string name, Texture2D atlas, Rect2 region, Vector2 grip) => new()
    {
        Name = name,
        Texture = atlas,
        Centered = false,
        RegionEnabled = true,
        RegionFilterClipEnabled = true,
        RegionRect = region,
        Offset = -grip,
        Scale = Vector2.One * 0.25f
    };

    public void PlayDeal(Vector2 origin, Vector2 target)
    {
        Vector2 gripOffset = new(64, 78);
        Begin(origin, origin + gripOffset);
        _right.Rotation = Math.Clamp((target - origin).Angle() * 0.35f, -0.2f, 0.2f);
        _motion!.TweenProperty(_right, "position", target + gripOffset, CardView.TravelSeconds);
        Finish(target + gripOffset + new Vector2(26, 50), 0.18);
    }

    public void PlayPeek(Vector2 deck)
    {
        Begin(deck, deck + new Vector2(116, 123));
        _motion!.TweenProperty(_right, "position", deck + new Vector2(101, 102), 0.22);
        _motion.TweenInterval(0.18);
        Finish(deck + new Vector2(125, 138), 0.2);
    }

    public void PlaySwap(Vector2 deck)
    {
        Begin(deck, deck + new Vector2(96, 127));
        _motion!.TweenProperty(_right, "position", deck + new Vector2(48, 74), 0.24);
        Finish(deck + new Vector2(102, 106), 0.2);
    }

    private void Begin(Vector2 deck, Vector2 dealingGrip)
    {
        _motion?.Kill();
        _left.Position = deck + new Vector2(17, 56);
        _right.Position = dealingGrip;
        _right.Rotation = 0;
        Modulate = Colors.White;
        _motion = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void Finish(Vector2 exit, double duration)
    {
        _motion!.TweenProperty(_right, "position", exit, duration);
        _motion.Parallel().TweenProperty(this, "modulate:a", 0f, duration);
    }

    public void SetPaused(bool paused)
    {
        if (_motion is not { } motion || !motion.IsValid())
            return;
        if (paused)
            motion.Pause();
        else
            motion.Play();
    }

    public void ResetMotion()
    {
        _motion?.Kill();
        Modulate = Colors.Transparent;
    }

    public override void _ExitTree() => _motion?.Kill();
}
