using Godot;
using House.Risk;
using House.Screens;

namespace House.Table;

public partial class RiskGauge : Control
{
    private const int SegmentCount = 10;
    private readonly string _title;
    private readonly bool _crowd;
    private Label _reading = null!;
    private Label _level = null!;
    private float _fill;
    private Color _color;

    public RiskGauge(string title, bool crowd)
    {
        _title = title;
        _crowd = crowd;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Ready()
    {
        _reading = NoirTheme.Body("", 16, NoirTheme.Cream);
        _reading.Position = new Vector2(43, 0);
        _reading.Size = new Vector2(Size.X - 43, 25);
        AddChild(_reading);
        _level = NoirTheme.Body("", 16, NoirTheme.Muted);
        _level.Position = new Vector2(43, 44);
        _level.Size = new Vector2(Size.X - 43, 24);
        AddChild(_level);
    }

    public void Update(int value, int maximum, RiskAlertLevel level)
    {
        _fill = (float)value / maximum * SegmentCount;
        _color = level >= RiskAlertLevel.Danger ? new Color("e06857") : NoirTheme.Gold;
        _reading.Text = $"{_title}  {value}/{maximum}";
        _level.Text = level switch
        {
            RiskAlertLevel.Critical => "Критичний ризик",
            RiskAlertLevel.Danger => "Небезпека",
            RiskAlertLevel.Caution => "Підвищена увага",
            _ => "Спокій"
        };
        _level.Modulate = level == RiskAlertLevel.Calm ? Colors.White : _color;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawCircle(new Vector2(19, 30), 17, new Color("34282c"), true, -1, true);
        if (_crowd)
        {
            DrawPerson(new Vector2(11, 31), 3);
            DrawPerson(new Vector2(27, 31), 3);
        }
        DrawPerson(new Vector2(19, 29), 5);

        const float gap = 3;
        float width = (Size.X - 43 - gap * (SegmentCount - 1)) / SegmentCount;
        for (int segment = 0; segment < SegmentCount; segment++)
        {
            Vector2 origin = new(43 + segment * (width + gap), 27);
            DrawRect(new Rect2(origin, new Vector2(width, 12)), new Color("433741"));
            float filled = Math.Clamp(_fill - segment, 0, 1);
            if (filled > 0)
                DrawRect(new Rect2(origin, new Vector2(width * filled, 12)), _color);
        }
    }

    private void DrawPerson(Vector2 center, float radius)
    {
        DrawCircle(center - new Vector2(0, radius), radius, NoirTheme.Cream, true, -1, true);
        DrawArc(center + new Vector2(0, radius + 3), radius + 1, Mathf.Pi, Mathf.Tau, 12, NoirTheme.Cream, 3, true);
    }
}
