using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class FirstGameGuideScreen : PanelContainer
{
    private readonly FirstGameGuideConfig _guide;
    private int _index;
    private Label _title = null!;
    private Label _lead = null!;
    private VBoxContainer _cardsBox = null!;
    private Label _takeaway = null!;
    private Button _prev = null!;
    private Button _next = null!;
    private readonly List<Button> _tabs = new();
    private ScrollContainer _scroll = null!;
    private PanelContainer _zoomOverlay = null!;
    private TextureRect _zoomTexture = null!;
    private Label _zoomCaption = null!;
    private Button _closeZoom = null!;
    private Button? _zoomSource;

    public event Action? Closed;
    public event Action? DetailedRulesRequested;

    public FirstGameGuideScreen(FirstGameGuideConfig guide)
    {
        _guide = guide;
        _guide.Validate();
    }

    public override void _Ready()
    {
        NoirTheme.StyleFullScreen(this, 24);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 12);
        AddChild(root);

        var toc = new HBoxContainer();
        toc.AddThemeConstantOverride("separation", 6);
        for (int i = 0; i < _guide.Lessons.Length; i++)
        {
            int idx = i;
            var tab = NoirTheme.StyleSecondary(new Button { Text = $"{i + 1}. {_guide.Lessons[i].Title}", ToggleMode = true }, 14);
            tab.Pressed += () => { _index = idx; Render(); };
            toc.AddChild(tab);
            _tabs.Add(tab);
        }
        var tocScroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 42), VerticalScrollMode = ScrollContainer.ScrollMode.Disabled };
        tocScroll.AddChild(toc);
        root.AddChild(tocScroll);

        _title = NoirTheme.Heading("", 24);
        _lead = NoirTheme.Body("", 16, NoirTheme.Muted);
        root.AddChild(_title);
        root.AddChild(_lead);

        _scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _cardsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _cardsBox.AddThemeConstantOverride("separation", 10);
        _scroll.AddChild(_cardsBox);
        root.AddChild(_scroll);

        _takeaway = NoirTheme.Body("", 15, NoirTheme.Gold);
        root.AddChild(_takeaway);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", 10);
        _prev = NoirTheme.StyleSecondary(new Button { Text = "Назад", CustomMinimumSize = new Vector2(130, 44) });
        _next = NoirTheme.StylePrimary(new Button { Text = "Далі", CustomMinimumSize = new Vector2(150, 44) }, 16);
        var close = NoirTheme.StyleSecondary(new Button { Text = "До каталогу", CustomMinimumSize = new Vector2(130, 44) });
        _prev.Pressed += () => { _index = Math.Max(0, _index - 1); Render(); };
        _next.Pressed += () => { _index = Math.Min(_guide.Lessons.Length - 1, _index + 1); Render(); };
        close.Pressed += () => Closed?.Invoke();
        nav.AddChild(_prev);
        nav.AddChild(_next);
        var details = NoirTheme.StyleSecondary(new Button { Text = "Докладні правила" });
        details.Pressed += () => DetailedRulesRequested?.Invoke();
        nav.AddChild(details);
        nav.AddChild(close);
        root.AddChild(nav);

        BuildZoomOverlay();
        Render();
        _next.GrabFocus();
    }

    private void BuildZoomOverlay()
    {
        _zoomOverlay = new PanelContainer { Visible = false };
        _zoomOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        _zoomOverlay.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color(0.02f, 0.03f, 0.03f, 0.94f), 28));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        _zoomOverlay.AddChild(box);

        _zoomCaption = NoirTheme.Heading("", 20);
        box.AddChild(_zoomCaption);

        _zoomTexture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        box.AddChild(_zoomTexture);

        _closeZoom = NoirTheme.StylePrimary(new Button { Text = "Закрити збільшення", CustomMinimumSize = new Vector2(200, 42) });
        _closeZoom.Pressed += CloseZoom;
        box.AddChild(_closeZoom);
        AddChild(_zoomOverlay);
    }

    private void Render()
    {
        GuideLesson lesson = _guide.Lessons[_index];
        _title.Text = $"{_index + 1}/{_guide.Lessons.Length} · {lesson.Title}";
        _lead.Text = lesson.Lead;
        _takeaway.Text = $"Головне: {lesson.Takeaway}";
        for (int i = 0; i < _tabs.Count; i++)
        {
            _tabs[i].SetPressedNoSignal(i == _index);
        }

        foreach (Node child in _cardsBox.GetChildren())
        {
            _cardsBox.RemoveChild(child);
            child.QueueFree();
        }
        _scroll.ScrollVertical = 0;

        foreach (GuideCard card in lesson.Cards)
        {
            var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            panel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(NoirTheme.CardBg, 14));
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 14);
            panel.AddChild(row);

            Texture2D? tex = NoirTheme.LoadTexture(card.Image);
            if (tex is not null)
            {
                var thumb = new TextureRect
                {
                    Texture = tex,
                    CustomMinimumSize = new Vector2(180, 110),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
                };
                var imgCol = new VBoxContainer();
                imgCol.AddChild(thumb);
                var zoomBtn = NoirTheme.StyleSecondary(new Button { Text = "Збільшити" }, 13);
                string caption = card.Title;
                zoomBtn.Pressed += () =>
                {
                    _zoomSource = zoomBtn;
                    _zoomTexture.Texture = tex;
                    _zoomCaption.Text = caption;
                    _zoomOverlay.Visible = true;
                    _closeZoom.GrabFocus();
                };
                imgCol.AddChild(zoomBtn);
                row.AddChild(imgCol);
            }

            var textCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            textCol.AddThemeConstantOverride("separation", 6);
            textCol.AddChild(NoirTheme.Heading(card.Title, 18));
            textCol.AddChild(NoirTheme.Body(card.Body, 15));
            row.AddChild(textCol);

            _cardsBox.AddChild(panel);
        }

        _prev.Disabled = _index == 0;
        _next.Disabled = _index >= _guide.Lessons.Length - 1;
    }

    public override void _Input(InputEvent input)
    {
        if (_zoomOverlay is null || !_zoomOverlay.Visible || input is not InputEventKey { Pressed: true } key)
            return;

        if (key.Keycode == Key.Escape)
            CloseZoom();
        else if (key.Keycode is not (Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down))
            return;

        GetViewport().SetInputAsHandled();
    }

    private void CloseZoom()
    {
        _zoomOverlay.Hide();
        _zoomSource?.GrabFocus();
    }
}
