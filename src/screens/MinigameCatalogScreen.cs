using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class MinigameCatalogScreen : PanelContainer
{
    private readonly IReadOnlyList<MinigameCatalogEntry> _entries;

    public event Action<string>? MinigameSelected;
    public event Action? Closed;

    public MinigameCatalogScreen(IReadOnlyList<MinigameCatalogEntry> entries)
    {
        MinigameCatalogValidator.Validate(entries);
        _entries = entries;
    }

    public override void _Ready()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        AddChild(box);

        box.AddChild(new Label { Text = "Каталог мініігор" });

        foreach (var group in _entries.GroupBy(e => e.Group))
        {
            box.AddChild(new Label { Text = $"— {group.Key} —" });
            foreach (MinigameCatalogEntry entry in group)
            {
                var button = new Button { Text = $"{entry.Title} — {entry.Description}" };
                string id = entry.Id;
                button.Pressed += () => MinigameSelected?.Invoke(id);
                box.AddChild(button);
            }
        }

        var back = new Button { Text = "До меню" };
        back.Pressed += () => Closed?.Invoke();
        box.AddChild(back);
    }
}
