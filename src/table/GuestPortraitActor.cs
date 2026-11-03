using Godot;

namespace House.Table;

public partial class GuestPortraitActor : Node2D
{
    public int Seat { get; set; }
    private Sprite2D _head = null!;
    private AtlasTexture[] _expressions = Array.Empty<AtlasTexture>();
    private int _mood = -1;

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

        SetMood(0);
    }

    public void SetMood(int mood)
    {
        int clamped = Math.Clamp(mood, 0, 2);
        if (_mood == clamped || _expressions.Length == 0)
            return;
        _mood = clamped;
        _head.Texture = _expressions[_mood];
    }
}
