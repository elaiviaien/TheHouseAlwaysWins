using Godot;
using House.Screens;

namespace House.Table;

public partial class DiceTableActor : Node2D
{
    private readonly Node2D[] _dice = { new(), new() };
    private readonly Sprite2D[] _faces = { new(), new() };
    private readonly AtlasTexture[] _textures = new AtlasTexture[6];
    private readonly Tween?[] _settles = new Tween?[2];
    private Label _targetLabel = null!;
    private Label _rimEffectLabel = null!;
    private Label _resultBadge = null!;
    private Control _aimPresentation = null!;
    private int _rim;
    private bool _aiming;
    private bool _tooStrong;
    private bool _qualified;
    private float _releaseBand;
    private int _first = 1;
    private int _second = 1;
    private float _power;
    private float _idealPower = 0.5f;

    public override void _Ready()
    {
        Texture2D atlas = GD.Load<Texture2D>("res://assets/art/reference/dice-faces.svg");
        for (int face = 0; face < 6; face++)
            _textures[face] = new AtlasTexture { Atlas = atlas, Region = new Rect2(face * 128, 0, 128, 128) };

        AddChild(BuildFeltLegend());

        for (int die = 0; die < 2; die++)
        {
            _dice[die].Position = new Vector2(die == 0 ? -82 : 82, 0);
            _dice[die].Scale = new Vector2(0.85f, 0.85f);
            _dice[die].AddChild(new Sprite2D { Texture = _textures[0], Position = new Vector2(5, 8), Modulate = new Color("08050b80") });
            _faces[die].Texture = _textures[0];
            _dice[die].AddChild(_faces[die]);
            AddChild(_dice[die]);
        }

        _aimPresentation = new Control { Name = "DiceAim", MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_aimPresentation);
        var randomMark = NoirTheme.Heading("?", 46);
        randomMark.Position = new Vector2(30, -34);
        randomMark.Size = new Vector2(104, 68);
        randomMark.HorizontalAlignment = HorizontalAlignment.Center;
        randomMark.VerticalAlignment = VerticalAlignment.Center;
        randomMark.MouseFilter = Control.MouseFilterEnum.Ignore;
        _aimPresentation.AddChild(randomMark);

        AddDieLabel("1-й · керований", new Vector2(-170, 56), NoirTheme.Gold);
        AddDieLabel("2-й · випадковий (1–6)", new Vector2(-4, 56), NoirTheme.Cream);

        _rimEffectLabel = NoirTheme.Body("", 14, NoirTheme.Gold);
        _rimEffectLabel.Position = new Vector2(-235, 79);
        _rimEffectLabel.Size = new Vector2(470, 22);
        _rimEffectLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _rimEffectLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _aimPresentation.AddChild(_rimEffectLabel);

        _targetLabel = NoirTheme.Body("", 15, NoirTheme.Cream);
        _targetLabel.Name = "DiceReleaseCue";
        _targetLabel.Position = new Vector2(-235, 124);
        _targetLabel.Size = new Vector2(470, 26);
        _targetLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _targetLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _aimPresentation.AddChild(_targetLabel);

        _resultBadge = NoirTheme.Heading("", 20);
        _resultBadge.Position = new Vector2(-220, 62);
        _resultBadge.Size = new Vector2(440, 32);
        _resultBadge.HorizontalAlignment = HorizontalAlignment.Center;
        _resultBadge.MouseFilter = Control.MouseFilterEnum.Ignore;
        _resultBadge.Hide();
        AddChild(_resultBadge);

        _aimPresentation.Hide();
    }

    private static PanelContainer BuildFeltLegend()
    {
        var panel = new PanelContainer
        {
            Name = "DiceFeltRules",
            Position = new Vector2(-224, -162),
            Size = new Vector2(448, 76),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        panel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101ae0"), 8, new Color("8c703acc")));
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 2);

        Label title = NoirTheme.Heading("Кості · мета казино: щоб ставки гостей програли", 14);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.MouseFilter = Control.MouseFilterEnum.Ignore;

        Label pass = NoirTheme.Body("Прохід: 2, 3, 12 → казино · 7, 11 → гість ×2 · інше → повернення", 13, NoirTheme.Cream);
        pass.HorizontalAlignment = HorizontalAlignment.Center;
        pass.MouseFilter = Control.MouseFilterEnum.Ignore;

        Label doubles = NoirTheme.Body("Дубль: різні → казино · однакові грані → гість ×4", 13, NoirTheme.Cream);
        doubles.HorizontalAlignment = HorizontalAlignment.Center;
        doubles.MouseFilter = Control.MouseFilterEnum.Ignore;

        box.AddChild(title);
        box.AddChild(pass);
        box.AddChild(doubles);
        panel.AddChild(box);
        return panel;
    }

    private void AddDieLabel(string text, Vector2 position, Color color)
    {
        var label = NoirTheme.Body(text, 15, color);
        label.Position = position;
        label.Size = new Vector2(176, 22);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        _aimPresentation.AddChild(label);
    }

    public void SetAimState(int rim, int targetFace, float power, float idealPower, float releaseBand, bool tooStrong, bool holding, bool qualified)
    {
        _aiming = true;
        _rim = rim;
        _first = Math.Clamp(targetFace, 1, 6);
        _power = Math.Clamp(power, 0f, 1f);
        _idealPower = Math.Clamp(idealPower, 0f, 1f);
        _tooStrong = tooStrong;
        _qualified = qualified;
        _releaseBand = releaseBand;
        _faces[0].Texture = _textures[_first - 1];
        _faces[0].Modulate = Colors.White;
        _faces[1].Texture = _textures[Math.Clamp(_second, 1, 6) - 1];
        _faces[1].Modulate = new Color("ffffff35");
        _resultBadge.Hide();
        _aimPresentation.Show();

        (_rimEffectLabel.Text, Color rimColor) = DescribeRimEffect(_first);
        _rimEffectLabel.AddThemeColorOverride("font_color", rimColor);

        bool inZone = Math.Abs(_power - _idealPower) <= _releaseBand;
        _targetLabel.Text = !qualified ? "Оберіть бортик і «Підготувати відскок» — або «Кинути без трюку»"
            : tooStrong ? "■  Надто сильно"
            : !holding ? "●  Затисніть кнопку відскоку"
            : inZone ? "●  Відпустіть зараз"
            : _power < _idealPower ? "▲  Тримайте до зеленої зони" : "▲  Відпустіть";
        _targetLabel.AddThemeColorOverride("font_color", tooStrong ? NoirTheme.Danger
            : holding && inZone ? new Color("82e2b0") : NoirTheme.Cream);
        QueueRedraw();
    }

    private static (string Text, Color Color) DescribeRimEffect(int firstFace)
    {
        int houseWins = 0;
        int guestWins = 0;
        var houseSums = new List<int>();
        var guestSums = new List<int>();
        for (int second = 1; second <= 6; second++)
        {
            int sum = firstFace + second;
            if (sum is 2 or 3 or 12)
            {
                houseWins++;
                houseSums.Add(sum);
            }
            else if (sum is 7 or 11)
            {
                guestWins++;
                guestSums.Add(sum);
            }
        }

        string housePart = houseSums.Count > 0 ? $"казино бере {string.Join(", ", houseSums)} ({houseWins}/6)" : "казино 0/6";
        string guestPart = $"гість бере {string.Join(", ", guestSums)} ({guestWins}/6)";
        Color color = houseWins > guestWins ? new Color("82e2b0") : houseWins == 0 ? NoirTheme.Danger : NoirTheme.Gold;
        return ($"Грань {firstFace} + [1–6]: «Прохід» → {housePart} · {guestPart}", color);
    }

    public void PlayRollResult(int first, int second)
    {
        _first = Math.Clamp(first, 1, 6);
        _second = Math.Clamp(second, 1, 6);
        _aiming = false;
        _aimPresentation.Hide();
        _faces[0].Modulate = Colors.White;
        _faces[1].Modulate = Colors.White;
        int sum = _first + _second;
        string passResult = sum is 2 or 3 or 12 ? "Прохід → казино" : sum is 7 or 11 ? "Прохід → гість ×2" : "Прохід → повернення";
        string doubleResult = _first == _second ? "Дубль → гість ×4" : "Дубль → казино";
        _resultBadge.Text = $"{_first} + {_second} = {sum}  ·  {passResult}  ·  {doubleResult}";
        _resultBadge.Show();

        for (int die = 0; die < 2; die++)
        {
            _settles[die]?.Kill();
            Vector2 rest = new(die == 0 ? -82 : 82, 0);
            _dice[die].Position = rest + new Vector2(die == 0 ? -24 : 24, -42);
            _dice[die].Rotation = die == 0 ? -0.45f : 0.45f;
            _faces[die].Texture = _textures[(die == 0 ? _first : _second) - 1];
            var tw = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
            _settles[die] = tw;
            tw.TweenProperty(_dice[die], "position", rest, 0.42);
            tw.TweenProperty(_dice[die], "rotation", die == 0 ? -0.07f : 0.07f, 0.42);
        }
        QueueRedraw();
    }

    public void SetPaused(bool paused)
    {
        foreach (Tween? tween in _settles)
        {
            if (tween is null || !tween.IsValid())
                continue;
            if (paused)
                tween.Pause();
            else
                tween.Play();
        }
    }

    public override void _Draw()
    {
        if (!_aiming)
            return;

        DrawRim(0, new Vector2(-224, 37), new Vector2(-183, -75));
        DrawRim(1, new Vector2(-183, -75), new Vector2(183, -75));
        DrawRim(2, new Vector2(183, -75), new Vector2(224, 37));
        DrawRect(new Rect2(-141, -59, 118, 118), NoirTheme.Gold, false, 2, true);
        if (!_qualified)
            return;
        var bar = new Rect2(-140, 104, 280, 15);
        DrawRect(bar, new Color("12101acc"));
        float left = Math.Max(0, _idealPower - _releaseBand);
        float right = Math.Min(1, _idealPower + _releaseBand);
        DrawRect(new Rect2(bar.Position.X + bar.Size.X * left, bar.Position.Y,
            bar.Size.X * (right - left), bar.Size.Y), new Color("4e9876"));
        float cursorX = bar.Position.X + bar.Size.X * _power;
        DrawLine(new Vector2(cursorX, bar.Position.Y - 5), new Vector2(cursorX, bar.End.Y + 5),
            _tooStrong ? NoirTheme.Danger : Colors.White, 4);
    }

    private void DrawRim(int rim, Vector2 from, Vector2 to) =>
        DrawLine(from, to, rim == _rim ? NoirTheme.Gold : new Color("a78a5277"), rim == _rim ? 7 : 3, true);

    public override void _ExitTree()
    {
        foreach (Tween? tw in _settles)
            tw?.Kill();
    }
}
