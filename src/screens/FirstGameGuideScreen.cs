using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class FirstGameGuideScreen : PanelContainer
{
    private readonly FirstGameGuideConfig _guide;
    private int _index;
    private Label _title = null!;
    private Label _lead = null!;
    private Label _cards = null!;
    private Label _takeaway = null!;
    private Button _prev = null!;
    private Button _next = null!;

    public event Action? Closed;

    public FirstGameGuideScreen(FirstGameGuideConfig guide)
    {
        _guide = guide;
        _guide.Validate();
    }

    public override void _Ready()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        AddChild(box);

        _title = new Label();
        _lead = new Label();
        _cards = new Label();
        _takeaway = new Label();
        box.AddChild(_title);
        box.AddChild(_lead);
        box.AddChild(_cards);
        box.AddChild(_takeaway);

        var nav = new HBoxContainer();
        _prev = new Button { Text = "Назад" };
        _next = new Button { Text = "Далі" };
        var close = new Button { Text = "Закрити" };
        _prev.Pressed += () => { _index = Math.Max(0, _index - 1); Render(); };
        _next.Pressed += () => { _index = Math.Min(_guide.Lessons.Length - 1, _index + 1); Render(); };
        close.Pressed += () => Closed?.Invoke();
        nav.AddChild(_prev);
        nav.AddChild(_next);
        nav.AddChild(close);
        box.AddChild(nav);

        Render();
        _next.GrabFocus();
    }

    private void Render()
    {
        GuideLesson lesson = _guide.Lessons[_index];
        _title.Text = $"{_index + 1}/{_guide.Lessons.Length} · {lesson.Title}";
        _lead.Text = lesson.Lead;
        _cards.Text = string.Join("\n\n", lesson.Cards.Select(c => $"{c.Title}: {c.Body}"));
        _takeaway.Text = lesson.Takeaway;
        _prev.Disabled = _index == 0;
        _next.Disabled = _index >= _guide.Lessons.Length - 1;
    }
}
