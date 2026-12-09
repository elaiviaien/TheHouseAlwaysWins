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
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        SetAnchorsPreset(LayoutPreset.FullRect);
        NoirTheme.AddBackdrop(this, 0.35f);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(580, 0) };
        card.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(NoirTheme.CardBg, 28, NoirTheme.Gold));
        center.AddChild(card);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        card.AddChild(box);

        box.AddChild(NoirTheme.Heading("Налаштування", 28));
        box.AddChild(NoirTheme.Body("Зміни зберігаються автоматично.", 14, NoirTheme.Muted));

        var extended = SettingToggle("Допомога з таймінгами", _current.ExtendedTiming,
            on => Apply(_current with { ExtendedTiming = on }));
        box.AddChild(extended);
        box.AddChild(SettingToggle("Повний екран", _current.Fullscreen, on => Apply(_current with { Fullscreen = on })));
        box.AddChild(SettingToggle("Без звуку", _current.Muted, on => Apply(_current with { Muted = on })));

        box.AddChild(NoirTheme.Body("Гучність музики", 15));
        var music = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = _current.MusicVolume };
        music.ValueChanged += value => Apply(_current with { MusicVolume = value });
        box.AddChild(music);

        box.AddChild(NoirTheme.Body("Гучність звукових ефектів", 15));
        var effects = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = _current.EffectsVolume };
        effects.ValueChanged += value => Apply(_current with { EffectsVolume = value });
        box.AddChild(effects);

        var back = NoirTheme.StylePrimary(new Button { Text = "Назад", CustomMinimumSize = new Vector2(0, 46) }, 16);
        back.Pressed += () => Closed?.Invoke();
        box.AddChild(back);
        extended.GrabFocus();
    }

    private static CheckButton SettingToggle(string label, bool initial, Action<bool> apply)
    {
        var button = new CheckButton { ButtonPressed = initial, CustomMinimumSize = new Vector2(0, 38) };
        button.AddThemeFontSizeOverride("font_size", 16);
        void ShowState(bool enabled) => button.Text = $"{label}   ·   {(enabled ? "Увімкнено" : "Вимкнено")}";
        ShowState(initial);
        button.Toggled += enabled =>
        {
            ShowState(enabled);
            apply(enabled);
        };
        return button;
    }

    private void Apply(PlayerSettings updated)
    {
        _current = updated;
        _store.Write(_current, _config);
        SettingsApplied?.Invoke(_current);
    }
}
