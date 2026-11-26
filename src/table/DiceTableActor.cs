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
    private Label _rimHelp = null!;
    private Label _faceHelp = null!;
    private Label _powerHelp = null!;
    private Label _houseHelp = null!;
    private Control _aimPresentation = null!;
    private int _rim;
    private bool _aiming;
    private bool _tooStrong;
    private int _first = 1;
    private int _second = 1;
    private float _power;
    private float _idealPower = 0.5f;

    public override void _Ready()
    {
        Texture2D atlas = GD.Load<Texture2D>("res://assets/art/reference/dice-faces.svg");
        for (int face = 0; face < 6; face++)
            _textures[face] = new AtlasTexture { Atlas = atlas, Region = new Rect2(face * 128, 0, 128, 128) };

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
        AddDieLabel("Керований", new Vector2(-160, 57), NoirTheme.Gold);
        AddDieLabel("Випадковий", new Vector2(4, 57), NoirTheme.Cream);
        _targetLabel = NoirTheme.Body("", 16, NoirTheme.Cream);
        _targetLabel.Position = new Vector2(-220, 123);
        _targetLabel.Size = new Vector2(440, 26);
        _targetLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _aimPresentation.AddChild(_targetLabel);

        var help = new PanelContainer { Name = "DiceHelp", Position = new Vector2(242, -115), Size = new Vector2(342, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        help.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101af4"), 13));
        _aimPresentation.AddChild(help);
        var guide = new VBoxContainer();
        guide.AddThemeConstantOverride("separation", 5);
        help.AddChild(guide);
        guide.AddChild(NoirTheme.Heading("Кидок із відскоком", 19));
        _rimHelp = AddHelp(guide, TableIcon.Rim, "Бортик");
        _faceHelp = AddHelp(guide, TableIcon.Dice, "Грань");
        _powerHelp = AddHelp(guide, TableIcon.Power, "Сила кидка");

        var betsPanel = new PanelContainer { Position = new Vector2(-612, -120), Size = new Vector2(342, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        betsPanel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("12101af4"), 13));
        _aimPresentation.AddChild(betsPanel);
        var bets = new VBoxContainer();
        bets.AddThemeConstantOverride("separation", 5);
        betsPanel.AddChild(bets);
        bets.AddChild(NoirTheme.Heading("Ставки гостей", 19));
        Label pass = AddHelp(bets, TableIcon.Dice, "Прохід · сума кубиків");
        pass.Text = "7 або 11: виплата ×2.\n2, 3 або 12: казино забирає ставку.\nІнша сума: ставка повертається.";
        Label doubles = AddHelp(bets, TableIcon.Target, "Дубль · два однакові числа");
        doubles.Text = "Збіг: виплата ×4. Інакше ставка казино.";
        _houseHelp = AddHelp(bets, TableIcon.Profit, "Мета круп'є · менші виплати");
        _aimPresentation.Hide();
    }

    public void SetHouseHint(string hint) => _houseHelp.Text = hint;

    private void AddDieLabel(string text, Vector2 position, Color color)
    {
        var label = NoirTheme.Body(text, 16, color);
        label.Position = position;
        label.Size = new Vector2(156, 24);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        _aimPresentation.AddChild(label);
    }

    private static Label AddHelp(VBoxContainer guide, TableIcon icon, string title)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(TableIcons.View(icon, NoirTheme.Gold));
        Label heading = NoirTheme.Heading(title, 16);
        heading.AutowrapMode = TextServer.AutowrapMode.Off;
        row.AddChild(heading);
        guide.AddChild(row);
        var description = NoirTheme.Body("", 15, NoirTheme.Cream);
        guide.AddChild(description);
        return description;
    }

    public void SetAimState(int rim, string rimName, int targetFace, float power, float idealPower, bool tooStrong, bool holding, bool qualified)
    {
        _aiming = true;
        _rim = rim;
        _first = Math.Clamp(targetFace, 1, 6);
        _power = Math.Clamp(power, 0f, 1f);
        _idealPower = Math.Clamp(idealPower, 0f, 1f);
        _tooStrong = tooStrong;
        _faces[0].Texture = _textures[_first - 1];
        _faces[1].Texture = _textures[Math.Clamp(_second, 1, 6) - 1];
        _aimPresentation.Show();
        _targetLabel.Text = $"Сила {_power:P0}     ·     Біла мітка {_idealPower:P0}";
        _rimHelp.Text = $"Край столу для відскоку. Золотим позначено {rimName} край.";
        _faceHelp.Text = $"Верхня сторона лівого кубика: {_first}.\nВідскок підвищує шанс цього числа.";
        _powerHelp.Text = !qualified ? "Спершу пройдіть мінігру для відскоку."
            : tooStrong ? "Надто сильно. Кидок помітять."
            : holding ? "Відпустіть кнопку біля білої мітки."
            : "Тримайте кнопку, щоб набрати силу.";
        _powerHelp.AddThemeColorOverride("font_color", tooStrong ? NoirTheme.Danger : NoirTheme.Cream);
        QueueRedraw();
    }

    public void PlayRollResult(int first, int second)
    {
        _first = Math.Clamp(first, 1, 6);
        _second = Math.Clamp(second, 1, 6);
        _aiming = false;
        _aimPresentation.Hide();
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
        var bar = new Rect2(-140, 102, 280, 14);
        DrawRect(bar, new Color("12101acc"));
        DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * _power, bar.Size.Y)),
            _tooStrong ? NoirTheme.Danger : NoirTheme.Gold);
        float idealX = bar.Position.X + bar.Size.X * _idealPower;
        DrawLine(new Vector2(idealX, bar.Position.Y - 6), new Vector2(idealX, bar.End.Y + 6), Colors.White, 3);
    }

    private void DrawRim(int rim, Vector2 from, Vector2 to) =>
        DrawLine(from, to, rim == _rim ? NoirTheme.Gold : new Color("a78a5277"), rim == _rim ? 7 : 3, true);

    public override void _ExitTree()
    {
        foreach (Tween? tw in _settles)
            tw?.Kill();
    }
}
