using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class TutorialScreen : PanelContainer
{
    private const string TutorialArt = "res://assets/art/tutorial/";
    private readonly TutorialHint[] _steps;
    private int _step;
    private Label _title = null!;
    private Label _body = null!;
    private TextureRect _image = null!;
    private Button _prev = null!;
    private Button _next = null!;
    private ScrollContainer _scroll = null!;

    public event Action? Closed;

    public TutorialScreen(TutorialConfig config)
    {
        config.Validate();
        _steps = config.Hints;
    }

    public override void _Ready()
    {
        NoirTheme.StyleFullScreen(this, 28);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 14);
        AddChild(root);

        _title = NoirTheme.Heading("", 26);
        root.AddChild(_title);
        _scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        root.AddChild(_scroll);
        var content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 18);
        _scroll.AddChild(content);
        _image = new TextureRect
        {
            CustomMinimumSize = new Vector2(0, 310),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        content.AddChild(_image);
        _body = NoirTheme.Body("", 20);
        content.AddChild(_body);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", 12);
        _prev = NoirTheme.StyleSecondary(new Button { Text = "Назад", CustomMinimumSize = new Vector2(110, 46) });
        _next = NoirTheme.StylePrimary(new Button { Text = "Далі", CustomMinimumSize = new Vector2(160, 46) }, 17);
        var menu = NoirTheme.StyleSecondary(new Button { Text = "До посібника" });

        _prev.Pressed += () => { _step--; Render(); };
        _next.Pressed += () => { _step++; Render(); };
        menu.Pressed += () => Closed?.Invoke();

        nav.AddChild(_prev);
        nav.AddChild(_next);
        nav.AddChild(menu);
        root.AddChild(nav);

        Render();
        _next.GrabFocus();
    }

    private void Render()
    {
        TutorialHint step = _steps[_step];
        _title.Text = $"Докладні правила ({_step + 1}/{_steps.Length}) · {step.Title}";
        _body.Text = step.Body;
        _image.Texture = NoirTheme.LoadTexture(TutorialArt + step.Image);
        _scroll.ScrollVertical = 0;
        _prev.Disabled = _step == 0;
        _next.Disabled = _step == _steps.Length - 1;
    }
}
