using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class MinigameCatalogScreen : PanelContainer
{
    private IReadOnlyList<MinigameCatalogEntry> _entries = Array.Empty<MinigameCatalogEntry>();
    private string _selectedGroup = "Усі";
    private string _query = "";
    private VBoxContainer _listBox = null!;
    private ScrollContainer _scroll = null!;

    public event Action<string>? MinigameSelected;
    public event Action? GuideRequested;
    public event Action? Closed;

    public void Configure(IReadOnlyList<MinigameCatalogEntry> entries)
    {
        MinigameCatalogValidator.Validate(entries);
        _entries = entries;
    }

    public override void _Ready()
    {
        NoirTheme.StyleFullScreen(this, 24);

        _scroll = GetNode<ScrollContainer>("%Scroll");
        _listBox = GetNode<VBoxContainer>("%Entries");
        NoirTheme.StyleSecondary(GetNode<Button>("%Guide")).Pressed += () => GuideRequested?.Invoke();
        NoirTheme.StyleSecondary(GetNode<Button>("%Back")).Pressed += () => Closed?.Invoke();
        var filterBar = GetNode<HBoxContainer>("%Filters");
        var search = GetNode<LineEdit>("%Search");
        search.TextChanged += text => { _query = text.Trim(); RenderList(); };

        var groups = new List<string> { "Усі" };
        groups.AddRange(_entries.Select(e => e.Group).Distinct());
        var filters = new ButtonGroup { AllowUnpress = false };
        foreach (string group in groups)
        {
            string captured = group;
            var btn = NoirTheme.StyleSecondary(new Button
            {
                Text = captured,
                ToggleMode = true,
                ButtonGroup = filters,
                ButtonPressed = captured == _selectedGroup
            }, 14);
            btn.Pressed += () => { _selectedGroup = captured; RenderList(); };
            filterBar.AddChild(btn);
        }
        search.GrabFocus();
        RenderList();
    }

    private void RenderList()
    {
        foreach (Node child in _listBox.GetChildren())
        {
            _listBox.RemoveChild(child);
            child.QueueFree();
        }
        _scroll.ScrollVertical = 0;

        IEnumerable<MinigameCatalogEntry> filtered = _entries.Where(e =>
            (_selectedGroup == "Усі" || e.Group == _selectedGroup)
            && (string.IsNullOrEmpty(_query)
                || e.Title.Contains(_query, StringComparison.OrdinalIgnoreCase)
                || e.Description.Contains(_query, StringComparison.OrdinalIgnoreCase)));

        int shown = 0;
        foreach (var group in filtered.GroupBy(e => e.Group))
        {
            _listBox.AddChild(NoirTheme.Heading($"— {group.Key} —", 18));
            foreach (MinigameCatalogEntry entry in group)
            {
                shown++;
                var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                panel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(NoirTheme.CardBg, 12));
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 12);
                panel.AddChild(row);

                Texture2D? tex = NoirTheme.LoadTexture(entry.Image);
                if (tex is not null)
                {
                    row.AddChild(new TextureRect
                    {
                        Texture = tex,
                        CustomMinimumSize = new Vector2(120, 74),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
                    });
                }

                var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                col.AddChild(NoirTheme.Heading(entry.Title, 17));
                col.AddChild(NoirTheme.Body(entry.Description, 14, NoirTheme.Muted));
                row.AddChild(col);

                string id = entry.Id;
                var launch = NoirTheme.StylePrimary(new Button { Text = "Запустити", CustomMinimumSize = new Vector2(138, 44) }, 15);
                launch.Pressed += () => MinigameSelected?.Invoke(id);
                row.AddChild(launch);

                _listBox.AddChild(panel);
            }
        }

        if (shown == 0)
            _listBox.AddChild(NoirTheme.Body("Нічого не знайдено за вашим запитом.", 16, NoirTheme.Muted));
    }
}
