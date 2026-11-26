using Godot;
using House.Core.Modes;
using House.Table.Logic;

namespace House.Table;

public partial class RouletteWheelView : Node2D
{
    private static readonly Color Gold = new("d9a441");
    private static readonly Color Cream = new("efe6d0");

    private readonly Node2D _rotor = new();
    private double _angle;
    private float _ballAngle = -Mathf.Pi / 2;
    private bool _planning;
    private bool _contact;
    private int _targetIndex;
    private float _contactArc;
    private float _magnetCharge = 1f;
    private float _magnetHeat;
    private Tween? _settle;

    public override void _Ready()
    {
        AddChild(_rotor);
        for (int index = 0; index < 37; index++)
        {
            int number = RouletteGame.Wheel[index];
            float angle = (float)(index * Math.Tau / 37 - Math.PI / 2);
            var label = new Label
            {
                Text = number.ToString(),
                Position = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 134 - new Vector2(12, 10),
                Size = new Vector2(24, 20),
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            label.AddThemeFontSizeOverride("font_size", 12);
            label.AddThemeColorOverride("font_color", Cream);
            _rotor.AddChild(label);
        }
    }

    public void ConfigurePlanning(int targetIndex, WheelManipulation gesture)
    {
        _targetIndex = Math.Clamp(targetIndex, 0, 36);
        _magnetCharge = (float)gesture.Charge;
        _magnetHeat = (float)gesture.Heat;
        _contact = gesture.Contact && gesture.Result is null;
        _contactArc = (float)(gesture.ContactHalfWidth * Math.Tau);
        _angle = -gesture.Phase * Math.Tau;
        _rotor.Rotation = (float)_angle;
        QueueRedraw();
    }

    public void SpinToResult(int winningNumber)
    {
        int idx = RouletteGame.Wheel.ToList().IndexOf(winningNumber);
        if (idx < 0)
            return;
        _settle?.Kill();
        double target = -idx * Math.Tau / 37;
        while (target > _angle - Math.Tau)
            target -= Math.Tau;
        float ballStart = _ballAngle;
        _planning = false;
        _settle = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _settle.TweenMethod(Callable.From<double>(v => { _angle = v; _rotor.Rotation = (float)_angle; QueueRedraw(); }), _angle, target, 1.05);
        _settle.TweenMethod(Callable.From<float>(v => { _ballAngle = v; QueueRedraw(); }), ballStart, -Mathf.Pi / 2 + Mathf.Tau * 2, 1.05);
    }

    public void ResetSpin()
    {
        _settle?.Kill();
        _settle = null;
        _planning = true;
        _ballAngle = -Mathf.Pi / 2;
    }

    public void SetPaused(bool paused)
    {
        if (_settle is not { } settle || !settle.IsValid())
            return;
        if (paused)
            settle.Pause();
        else
            settle.Play();
    }

    public override void _Draw()
    {
        DrawCircle(Vector2.Zero, 168, new Color("12101a"));
        DrawCircle(Vector2.Zero, 160, Gold);

        for (int index = 0; index < 37; index++)
        {
            double start = index * Math.Tau / 37 - Math.PI / 2 - Math.Tau / 74 + _angle;
            var points = new List<Vector2> { Vector2.Zero };
            for (int part = 0; part <= 4; part++)
            {
                double a = start + part * Math.Tau / 148;
                points.Add(new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * 155);
            }
            int number = RouletteGame.Wheel[index];
            Color color = number == 0 ? new Color("1e4d3b") : RouletteGame.IsRed(number) ? new Color("b03a2e") : new Color("211c27");
            DrawColoredPolygon(points.ToArray(), color);

        }

        DrawCircle(Vector2.Zero, 100, new Color("1e4d3b"));
        DrawArc(Vector2.Zero, 102, 0, Mathf.Tau, 80, Gold, 3, true);
        DrawCircle(Vector2.Zero, 34, new Color("2b1e2e"));
        DrawArc(Vector2.Zero, 35, 0, Mathf.Tau, 48, Gold, 2, true);

        // Magnet charge & heat rings
        if (_planning)
        {
            float center = (float)(_targetIndex * Math.Tau / 37 - Math.PI / 2 + _angle);
            DrawArc(Vector2.Zero, 157, center - _contactArc, center + _contactArc, 24, new Color("f4c553"), 5, true);
            DrawArc(Vector2.Zero, 68, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * _magnetCharge, 48, Gold, 4, true);
            if (_magnetHeat > 0.01f)
                DrawArc(Vector2.Zero, 58, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * _magnetHeat, 48, new Color("e05246"), 4, true);
        }

        Vector2 ball = new Vector2(Mathf.Cos(_ballAngle), Mathf.Sin(_ballAngle)) * 114;
        DrawCircle(ball + new Vector2(2, 3), 7, new Color("12101a88"));
        DrawCircle(ball, 6, Cream);

        // Top pointer
        Color pointer = _planning && _contact ? Cream : Gold;
        DrawLine(new Vector2(-8, -176), new Vector2(0, -160), pointer, 3, true);
        DrawLine(new Vector2(8, -176), new Vector2(0, -160), pointer, 3, true);
    }

    public override void _ExitTree() => _settle?.Kill();
}
