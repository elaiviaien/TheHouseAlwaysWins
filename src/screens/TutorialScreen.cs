using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class TutorialScreen : PanelContainer
{
    private readonly (string Title, string Body, string Image)[] _steps;
    private int _step;
    private Label _title = null!;
    private Label _body = null!;
    private TextureRect _image = null!;
    private Button _prev = null!;
    private Button _next = null!;

    public event Action? StartShiftRequested;
    public event Action? Closed;

    public TutorialScreen(TutorialConfig config)
    {
        config.Validate();
        var list = new List<(string, string, string)>();
        foreach (TutorialHint hint in config.Hints)
            list.Add((hint.Title, hint.Body, "res://assets/art/guide/cards.png"));
        list.Add(("Крок 1 · Раунд і картковий план",
            "Гості ставлять і добирають карти самі. Кнопки підглядання, перекладання та підміни відкривають вправу. Переможіть у ній і підтвердьте трюк, щоб виконати дію.",
            "res://assets/art/guide/cards.png"));
        list.Add(("Крок 2 · Рулетка та імпульс магніту",
            "Оберіть сектор і пройдіть вправу «Підготувати магніт». Потім коротко утримуйте магніт у золотій дузі. Стежте за нагрівом: перегрів підвищує підозру.",
            "res://assets/art/guide/wheel-pulse.png"));
        list.Add(("Крок 3 · Кості та підготовка відскоку",
            "Гості ставлять на суму («Прохід») або на два однакові числа («Дубль»). Оберіть бортик і переможіть у вправі відскоку. Потім утримуйте кнопку й відпустіть біля білої мітки.",
            "res://assets/art/guide/dice.png"));
        list.Add(("Крок 4 · Удача, ризик і підсумок зміни",
            "Для трюку потрібна перемога у вправі. Невдала спроба знижує удачу круп'є та підвищує підозру гостей. Між раундами можна окремо зіграти в автомат чи підкинути монетку.",
            "res://assets/art/guide/shift-summary.png"));
        _steps = list.ToArray();
    }

    public override void _Ready()
    {
        NoirTheme.StyleFullScreen(this, 28);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 14);
        AddChild(root);

        _title = NoirTheme.Heading("", 26);
        _body = NoirTheme.Body("", 17);
        _image = new TextureRect
        {
            CustomMinimumSize = new Vector2(0, 260),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };

        root.AddChild(_title);
        root.AddChild(_image);
        root.AddChild(_body);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", 12);
        _prev = NoirTheme.StyleSecondary(new Button { Text = "Назад", CustomMinimumSize = new Vector2(120, 46) });
        _next = NoirTheme.StylePrimary(new Button { Text = "Далі", CustomMinimumSize = new Vector2(180, 46) }, 17);
        var skip = NoirTheme.StyleAccent(new Button { Text = "Почати зміну одразу", CustomMinimumSize = new Vector2(200, 46) });
        var menu = NoirTheme.StyleSecondary(new Button { Text = "До меню", CustomMinimumSize = new Vector2(120, 46) });

        _prev.Pressed += () => { _step = Math.Max(0, _step - 1); Render(); };
        _next.Pressed += () =>
        {
            if (_step < _steps.Length - 1)
            {
                _step++;
                Render();
            }
            else
            {
                StartShiftRequested?.Invoke();
            }
        };
        skip.Pressed += () => StartShiftRequested?.Invoke();
        menu.Pressed += () => Closed?.Invoke();

        nav.AddChild(_prev);
        nav.AddChild(_next);
        nav.AddChild(skip);
        nav.AddChild(menu);
        root.AddChild(nav);

        Render();
        _next.GrabFocus();
    }

    private void Render()
    {
        var (title, body, imagePath) = _steps[_step];
        _title.Text = $"Навчання ({_step + 1}/{_steps.Length}) · {title}";
        _body.Text = body;
        _image.Texture = NoirTheme.LoadTexture(imagePath);
        _prev.Disabled = _step == 0;
        _next.Text = _step == _steps.Length - 1 ? "Почати 1-шу зміну" : "Далі";
    }
}
