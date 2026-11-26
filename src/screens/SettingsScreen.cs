using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class SettingsScreen : PanelContainer
{
    private readonly SettingsConfig _config;
    private readonly SettingsStore _store;
    private PlayerSettings _current;

    public event Action<PlayerSettings>? SettingsApplied;
    public event Action? Closed;

    public SettingsScreen(SettingsConfig config, SettingsStore store, PlayerSettings current)
    {
        _config = config;
        _store = store;
        _current = current;
    }

    public override void _Ready()
    {
        NoirTheme.StyleFullScreen(this, 28);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        AddChild(box);

        box.AddChild(NoirTheme.Heading("Налаштування", 26));

        var extended = new CheckButton { Text = "Допомога з точними діями (розширені таймінги)", ButtonPressed = _current.ExtendedTiming };
        extended.Toggled += on => Apply(_current with { ExtendedTiming = on });
        box.AddChild(extended);

        var fullscreen = new CheckButton { Text = "Повний екран", ButtonPressed = _current.Fullscreen };
        fullscreen.Toggled += on =>
        {
            Apply(_current with { Fullscreen = on });
            DisplayServer.WindowSetMode(on ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        };
        box.AddChild(fullscreen);

        var muted = new CheckButton { Text = "Вимкнути звук", ButtonPressed = _current.Muted };
        muted.Toggled += on => Apply(_current with { Muted = on });
        box.AddChild(muted);

        box.AddChild(new Label { Text = "Гучність музики" });
        var music = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = _current.MusicVolume };
        music.ValueChanged += value => Apply(_current with { MusicVolume = value });
        box.AddChild(music);

        box.AddChild(new Label { Text = "Гучність ефектів" });
        var effects = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = _current.EffectsVolume };
        effects.ValueChanged += value => Apply(_current with { EffectsVolume = value });
        box.AddChild(effects);

        var back = new Button { Text = "Назад" };
        back.Pressed += () => Closed?.Invoke();
        box.AddChild(back);
        extended.GrabFocus();
    }

    private void Apply(PlayerSettings updated)
    {
        _current = updated;
        _store.Write(_current, _config);
        SettingsApplied?.Invoke(_current);
    }
}
