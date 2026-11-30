using Godot;
using House.Risk;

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

        SetMood(RiskAlertLevel.Calm);
    }

    private static AtlasTexture Expression(string file, Rect2 region) => new()
    {
        Atlas = GD.Load<Texture2D>($"res://assets/art/reference/{file}.png"),
        Region = region
    };

    public void SetMood(RiskAlertLevel level)
    {
        int expression = level switch
        {
            RiskAlertLevel.Calm => 0,
            RiskAlertLevel.Caution => 1,
            RiskAlertLevel.Danger or RiskAlertLevel.Critical => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(level))
        };
        if (_mood == expression)
            return;
        _mood = expression;
        _head.Texture = _expressions[expression];
    }
}
