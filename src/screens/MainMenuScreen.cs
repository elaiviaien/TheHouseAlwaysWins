using Godot;

namespace House.Screens;

public partial class MainMenuScreen : PanelContainer
{
    public event Action? StartShiftRequested;
    public event Action? ContinueShiftRequested;
    public event Action? TutorialRequested;
    public event Action? GuideRequested;
    public event Action? MinigamesRequested;
    public event Action? SettingsRequested;
    public event Action? QuitRequested;

    private bool _hasCheckpoint;
    private Button _startButton = null!;
    private ConfirmationDialog? _confirmOverwrite;

    public MainMenuScreen() : this(false) { }

    public MainMenuScreen(bool hasCheckpoint)
    {
        _hasCheckpoint = hasCheckpoint;
    }

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        SetAnchorsPreset(LayoutPreset.FullRect);

        var bg = new TextureRect
        {
            Texture = NoirTheme.LoadTexture("res://assets/art/reference/table-noir-v1.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Modulate = new Color(0.55f, 0.55f, 0.58f, 1f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(460, 0) };
        card.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("111513eb"), 28));
        center.AddChild(card);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        card.AddChild(box);

        box.AddChild(NoirTheme.Heading("The House Always Wins", 32));
        box.AddChild(NoirTheme.Body("Нуарна зміна круп'є: блекджек, рулетка, кості, трюки й удача.", 15, NoirTheme.Muted));

        _startButton = AddAction(box, "Нова гра", OnNewGamePressed, primary: true);

        if (_hasCheckpoint)
            AddAction(box, "Продовжити зміну", () => ContinueShiftRequested?.Invoke(), accent: true);

        AddAction(box, "Навчання", () => TutorialRequested?.Invoke());
        AddAction(box, "Як грати", () => GuideRequested?.Invoke());
        AddAction(box, "Мініігри", () => MinigamesRequested?.Invoke());
        AddAction(box, "Налаштування", () => SettingsRequested?.Invoke());
        AddAction(box, "Вихід", () => QuitRequested?.Invoke());

        _confirmOverwrite = new ConfirmationDialog
        {
            Title = "Почати нову гру?",
            DialogText = "Знайдено збережену контрольну точку. Початок нової гри замінить поточний прогрес.",
            OkButtonText = "Почати заново",
            CancelButtonText = "Скасувати"
        };
        _confirmOverwrite.Confirmed += () => StartShiftRequested?.Invoke();
        AddChild(_confirmOverwrite);

        _startButton.GrabFocus();
    }

    private void OnNewGamePressed()
    {
        if (_hasCheckpoint && _confirmOverwrite is not null)
            _confirmOverwrite.PopupCentered();
        else
            StartShiftRequested?.Invoke();
    }

    private static Button AddAction(VBoxContainer parent, string text, Action callback, bool primary = false, bool accent = false)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, primary ? 50 : 44) };
        if (primary)
            NoirTheme.StylePrimary(button, 18);
        else if (accent)
            NoirTheme.StyleAccent(button, 16);
        else
            NoirTheme.StyleSecondary(button, 16);
        button.Pressed += callback;
        parent.AddChild(button);
        return button;
    }
}
