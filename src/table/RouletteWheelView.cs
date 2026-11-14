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
    private Control _pocketInput = null!;
    private Label _targetNumber = null!;
    private int _sectorRadius;
    private int _hoverIndex = -1;
    private bool _showTiming;
    private const float PocketStep = Mathf.Tau / 37;

    public event Action<int>? PocketSelected;

    public void ShowPracticeTip(bool show) => _pocketInput.TooltipText = show
        ? "Оберіть число на ободі. Стрілки переміщують ціль, коли колесо у фокусі." : "";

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
            label.AddThemeFontSizeOverride("font_size", 14);
            label.AddThemeConstantOverride("outline_size", 3);
            label.AddThemeColorOverride("font_outline_color", new Color("12101a"));
            label.AddThemeColorOverride("font_color", Cream);
            _rotor.AddChild(label);
        }

        _targetNumber = new Label
        {
            Position = new Vector2(-32, -21), Size = new Vector2(64, 42),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _targetNumber.AddThemeFontSizeOverride("font_size", 28);
        _targetNumber.AddThemeColorOverride("font_color", Gold);
        AddChild(_targetNumber);

        _pocketInput = new Control
        {
            Name = "WheelPocketInput", Position = new Vector2(-168, -168), Size = new Vector2(336, 336),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _pocketInput.GuiInput += HandlePocketInput;
        _pocketInput.MouseExited += () => SetHoveredPocket(-1);
        _pocketInput.FocusEntered += QueueRedraw;
        _pocketInput.FocusExited += QueueRedraw;
        AddChild(_pocketInput);
    }

    public void SetSelectionEnabled(bool enabled)
    {
        _pocketInput.MouseFilter = enabled ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
        _pocketInput.FocusMode = enabled ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
        if (!enabled)
        {
            _pocketInput.ReleaseFocus();
            SetHoveredPocket(-1);
        }
        QueueRedraw();
    }

    private void HandlePocketInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Keycode: Key.Left or Key.Right } key)
        {
            int step = key.Keycode == Key.Right ? 1 : -1;
            PocketSelected?.Invoke(Mathf.PosMod(_targetIndex + step, RouletteGame.Wheel.Count));
            _pocketInput.AcceptEvent();
            return;
        }

        if (input is not InputEventMouse mouse)
            return;

        Vector2 point = mouse.Position + _pocketInput.Position;
        float radius = point.Length();
        int hovered = radius is >= 102 and <= 166
            ? Mathf.PosMod(Mathf.RoundToInt((point.Angle() + Mathf.Pi / 2 - (float)_angle) / PocketStep), RouletteGame.Wheel.Count)
            : -1;
        SetHoveredPocket(hovered);
        if (hovered >= 0 && input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            _pocketInput.GrabFocus();
            PocketSelected?.Invoke(hovered);
            _pocketInput.AcceptEvent();
        }
    }

    private void SetHoveredPocket(int index)
    {
        if (index == _hoverIndex)
            return;
        _hoverIndex = index;
        _pocketInput.MouseDefaultCursorShape = index >= 0 ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
        QueueRedraw();
    }

    public void ConfigurePlanning(int targetIndex, int sectorRadius, WheelManipulation gesture, bool showTiming)
    {
        _targetIndex = Math.Clamp(targetIndex, 0, RouletteGame.Wheel.Count - 1);
        _targetNumber.Text = RouletteGame.Wheel[_targetIndex].ToString();
        _sectorRadius = sectorRadius;
        _showTiming = showTiming;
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
        _targetNumber.Hide();
        _settle = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _settle.TweenMethod(Callable.From<double>(v => { _angle = v; _rotor.Rotation = (float)_angle; QueueRedraw(); }), _angle, target, 1.05);
        _settle.TweenMethod(Callable.From<float>(v => { _ballAngle = v; QueueRedraw(); }), ballStart, -Mathf.Pi / 2 + Mathf.Tau * 2, 1.05);
    }

    public void ResetSpin()
    {
        _settle?.Kill();
        _settle = null;
        _planning = true;
        _targetNumber.Show();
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
        DrawCircle(Vector2.Zero, 160, new Color("75603d"));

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
            int distance = Math.Abs(index - _targetIndex);
            bool inSector = _planning && Math.Min(distance, RouletteGame.Wheel.Count - distance) <= _sectorRadius;
            if (inSector)
                color = color.Lerp(Gold, index == _targetIndex ? 0.64f : 0.30f);
            DrawColoredPolygon(points.ToArray(), color);
            if (inSector)
                DrawArc(Vector2.Zero, 158, (float)start, (float)start + PocketStep, 6, Gold, index == _targetIndex ? 6 : 4, true);
        }

        DrawCircle(Vector2.Zero, 100, new Color("1e4d3b"));
        DrawArc(Vector2.Zero, 102, 0, Mathf.Tau, 80, Gold, 3, true);
        DrawCircle(Vector2.Zero, 34, new Color("2b1e2e"));
        DrawArc(Vector2.Zero, 35, 0, Mathf.Tau, 48, Gold, 2, true);

        if (_hoverIndex >= 0 && _planning)
        {
            float hovered = _hoverIndex * PocketStep - Mathf.Pi / 2 + (float)_angle;
            DrawArc(Vector2.Zero, 162, hovered - PocketStep / 2, hovered + PocketStep / 2, 8, Cream, 4, true);
        }
        if (_pocketInput is not null && _pocketInput.HasFocus())
            DrawArc(Vector2.Zero, 171, 0, Mathf.Tau, 92, new Color("efe6d088"), 1.5f, true);

        // Magnet charge & heat rings
        if (_planning && _showTiming)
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
