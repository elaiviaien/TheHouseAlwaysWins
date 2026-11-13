using Godot;

namespace House.Table;

public partial class GuestPortraitActor : Node2D
{
    private Sprite2D _head = null!;
    private AtlasTexture[] _expressions = Array.Empty<AtlasTexture>();
    private int _mood = -1;

    public override void _Ready()
    {
        _head = GetNode<Sprite2D>("Head");

        var neutral = (AtlasTexture)_head.Texture;
        _expressions = new[]
        {
            neutral,
            Expression("clients-watching-v1", neutral.Region),
            Expression("clients-alarmed-v1", neutral.Region)
        };

        SetMood(0);
    }

    private static AtlasTexture Expression(string file, Rect2 region) => new()
    {
        Atlas = GD.Load<Texture2D>($"res://assets/art/reference/{file}.png"),
        Region = region
    };

    public void SetMood(int mood)
    {
        int clamped = Math.Clamp(mood, 0, 2);
        if (_mood == clamped || _expressions.Length == 0)
            return;
        _mood = clamped;
        _head.Texture = _expressions[_mood];
    }
}
