using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class SettingsScreen : PanelContainer
{
    private SettingsConfig _config = null!;
    private SettingsStore _store = null!;
    private PlayerSettings _current = null!;
    private Label _status = null!;
    private string _defaultStatus = "";

    public event Action<PlayerSettings>? SettingsApplied;
    public event Action? Closed;

    public void Configure(SettingsConfig config, SettingsStore store, PlayerSettings current)
    {
        _config = config;
        _store = store;
        _current = current;
    }

    public override void _Ready()
    {
        _status = GetNode<Label>("%Status");
        _defaultStatus = _status.Text;
        BindToggle("%Timing", _current.ExtendedTiming, on => Apply(_current with { ExtendedTiming = on }));
        BindToggle("%Fullscreen", _current.Fullscreen, on => Apply(_current with { Fullscreen = on }));
        BindToggle("%Mute", _current.Muted, on => Apply(_current with { Muted = on }));
        BindVolume("%Music", _current.MusicVolume, value => Apply(_current with { MusicVolume = value }));
        BindVolume("%Effects", _current.EffectsVolume, value => Apply(_current with { EffectsVolume = value }));

        NoirTheme.StylePrimary(GetNode<Button>("%Back"), 16).Pressed += () => Closed?.Invoke();
        GetNode<CheckButton>("%Timing").GrabFocus();
    }

    private void BindVolume(string path, double initial, Action<double> apply)
    {
        var slider = GetNode<HSlider>(path);
        slider.Value = initial;
        slider.ValueChanged += value => apply(value);
    }

    private void BindToggle(string path, bool initial, Action<bool> apply)
    {
        var button = GetNode<CheckButton>(path);
        string label = button.Text;
        button.ButtonPressed = initial;
        void ShowState(bool enabled) => button.Text = $"{label}   ·   {(enabled ? "Увімкнено" : "Вимкнено")}";
        ShowState(initial);
        button.Toggled += enabled =>
        {
            ShowState(enabled);
            apply(enabled);
        };
    }

    private void Apply(PlayerSettings updated)
    {
        _current = updated;
        try
        {
            _store.Write(updated, _config);
            _status.Text = _defaultStatus;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status.Text = "Не вдалося зберегти зміни. Вони діятимуть до виходу з гри.";
        }
        SettingsApplied?.Invoke(_current);
    }
}
