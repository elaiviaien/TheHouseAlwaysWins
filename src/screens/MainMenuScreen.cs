using Godot;

namespace House.Screens;

public partial class MainMenuScreen : PanelContainer
{
    public event Action? StartShiftRequested;
    public event Action? TutorialRequested;
    public event Action? GuideRequested;
    public event Action? MinigamesRequested;
    public event Action? SettingsRequested;

    private Button _startButton = null!;

    public override void _Ready()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        AddChild(box);

        var title = new Label { Text = "The House Always Wins" };
        box.AddChild(title);

        _startButton = AddAction(box, "Нова зміна", () => StartShiftRequested?.Invoke());
        AddAction(box, "Навчання", () => TutorialRequested?.Invoke());
        AddAction(box, "Як грати", () => GuideRequested?.Invoke());
        AddAction(box, "Каталог мініігор", () => MinigamesRequested?.Invoke());
        AddAction(box, "Налаштування", () => SettingsRequested?.Invoke());
        _startButton.GrabFocus();
    }

    private static Button AddAction(VBoxContainer parent, string text, Action callback)
    {
        var button = new Button { Text = text };
        button.Pressed += callback;
        parent.AddChild(button);
        return button;
    }
}
