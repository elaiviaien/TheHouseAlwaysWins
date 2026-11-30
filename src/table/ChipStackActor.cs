using Godot;

namespace House.Table;

public partial class ChipStackActor : Node2D
{
    [Export] public Color ChipColor { get; set; } = new("b03a2e");
    private readonly List<Node2D> _chips = new();
    private Texture2D? _baseTex;
    private Texture2D? _trimTex;
    private Tween? _drop;
    private int _count;
    private bool _paused;

    public void SetCount(int count)
    {
        int clamped = Math.Clamp(count, 0, 12);
        if (_count == clamped)
            return;
        _drop?.Kill();
        _baseTex ??= GD.Load<Texture2D>("res://assets/art/reference/chip-base.svg");
        _trimTex ??= GD.Load<Texture2D>("res://assets/art/reference/chip-trim.svg");

        while (_chips.Count < clamped)
        {
            var chip = new Node2D { Scale = new Vector2(0.78f, 0.78f) };
            chip.AddChild(new Sprite2D { Texture = _baseTex, Modulate = ChipColor });
            chip.AddChild(new Sprite2D { Texture = _trimTex });
            AddChild(chip);
            _chips.Add(chip);
        }

        for (int i = 0; i < _chips.Count; i++)
        {
            _chips[i].Visible = i < clamped;
            _chips[i].Position = new Vector2(0, -i * 5);
        }

        if (clamped > _count && clamped > 0)
        {
            Node2D top = _chips[clamped - 1];
            Vector2 rest = top.Position;
            top.Position = rest - new Vector2(0, 22);
            _drop = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _drop.TweenProperty(top, "position", rest, 0.22);
            if (_paused)
                _drop.Pause();
        }

        _count = clamped;
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (_drop?.IsValid() != true)
            return;
        if (paused)
            _drop.Pause();
        else
            _drop.Play();
    }

    public override void _ExitTree() => _drop?.Kill();
}
