using Godot;

namespace House.Screens;

public partial class MainMenuScreen : PanelContainer
{
    public event Action? StartShiftRequested;
    public event Action? ContinueShiftRequested;
    public event Action? TutorialRequested;
    public event Action? MinigamesRequested;
    public event Action? SettingsRequested;
    public event Action? QuitRequested;

    public bool HasCheckpoint { get; set; }
    private ConfirmationDialog _confirmOverwrite = null!;

    public override void _Ready()
    {
        Button continueButton = GetNode<Button>("%Continue");
        continueButton.Visible = HasCheckpoint;
        NoirTheme.StylePrimary(continueButton, 18);
        continueButton.Pressed += () => ContinueShiftRequested?.Invoke();

        Button startButton = GetNode<Button>("%Start");
        if (HasCheckpoint)
        {
            startButton.CustomMinimumSize = new Vector2(0, 44);
            NoirTheme.StyleSecondary(startButton, 16);
        }
        else
        {
            NoirTheme.StylePrimary(startButton, 18);
        }
        startButton.Pressed += OnNewGamePressed;

        BindAction("%Training", () => TutorialRequested?.Invoke());
        BindAction("%Minigames", () => MinigamesRequested?.Invoke());
        BindAction("%Settings", () => SettingsRequested?.Invoke());
        BindAction("%Quit", () => QuitRequested?.Invoke());

        _confirmOverwrite = GetNode<ConfirmationDialog>("%ConfirmOverwrite");
        _confirmOverwrite.Confirmed += () => StartShiftRequested?.Invoke();
        (HasCheckpoint ? continueButton : startButton).GrabFocus();
    }

    private void OnNewGamePressed()
    {
        if (HasCheckpoint)
            _confirmOverwrite.PopupCentered();
        else
            StartShiftRequested?.Invoke();
    }

    private void BindAction(string path, Action callback)
    {
        Button button = NoirTheme.StyleSecondary(GetNode<Button>(path), 16);
        button.Pressed += callback;
    }
}
