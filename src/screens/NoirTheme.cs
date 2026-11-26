using Godot;

namespace House.Screens;

public static class NoirTheme
{
    public static readonly Color FeltBg = new(0.065f, 0.11f, 0.095f, 1f);
    public static readonly Color CardBg = new(0.09f, 0.115f, 0.11f, 0.94f);
    public static readonly Color Gold = new(0.93f, 0.76f, 0.42f, 1f);
    public static readonly Color GoldHover = new(0.98f, 0.84f, 0.52f, 1f);
    public static readonly Color GoldPressed = new(0.76f, 0.59f, 0.26f, 1f);
    public static readonly Color Cream = new(0.95f, 0.92f, 0.85f, 1f);
    public static readonly Color InkDark = new(0.08f, 0.06f, 0.09f, 1f);
    public static readonly Color Muted = new(0.76f, 0.78f, 0.75f, 1f);
    public static readonly Color Danger = new(0.90f, 0.40f, 0.34f, 1f);

    public static StyleBoxFlat PanelStyle(Color? bg = null, int padding = 24, Color? border = null) => new()
    {
        BgColor = bg ?? FeltBg,
        ContentMarginLeft = padding,
        ContentMarginRight = padding,
        ContentMarginTop = padding,
        ContentMarginBottom = padding,
        CornerRadiusTopLeft = 8,
        CornerRadiusTopRight = 8,
        CornerRadiusBottomLeft = 8,
        CornerRadiusBottomRight = 8,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 2,
        BorderColor = border ?? new Color(0.55f, 0.44f, 0.24f, 0.75f),
        ShadowColor = new Color(0f, 0f, 0f, 0.45f),
        ShadowSize = 8,
        ShadowOffset = new Vector2(0, 4)
    };

    public static void StyleFullScreen(PanelContainer panel, int padding = 24)
    {
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", PanelStyle(FeltBg, padding));
    }

    public static void AddBackdrop(Control host, float brightness = 0.38f)
    {
        var bg = new TextureRect
        {
            Texture = LoadTexture("res://assets/art/reference/table-noir-v1.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Modulate = new Color(brightness, brightness, brightness + 0.03f, 1f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(bg);
    }

    public static Button StylePrimary(Button button, int fontSize = 17)
    {
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeColorOverride("font_color", InkDark);
        button.AddThemeColorOverride("font_hover_color", InkDark);
        button.AddThemeColorOverride("font_pressed_color", InkDark);
        button.AddThemeColorOverride("font_focus_color", InkDark);
        button.AddThemeColorOverride("font_disabled_color", new Color(0.32f, 0.28f, 0.22f, 1f));

        button.AddThemeStyleboxOverride("normal", ButtonBox(Gold, new Color("fff0c2"), 2, 14, 10));
        button.AddThemeStyleboxOverride("hover", ButtonBox(GoldHover, Colors.White, 2, 14, 10));
        button.AddThemeStyleboxOverride("pressed", ButtonBox(GoldPressed, Gold, 2, 14, 10));
        button.AddThemeStyleboxOverride("focus", ButtonBox(Gold, Colors.White, 2, 14, 10));
        button.AddThemeStyleboxOverride("disabled", ButtonBox(new Color("3a352c"), new Color("554d3f"), 1, 14, 10));
        return button;
    }

    public static Button StyleSecondary(Button button, int fontSize = 15)
    {
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeColorOverride("font_color", Cream);
        button.AddThemeColorOverride("font_hover_color", GoldHover);
        button.AddThemeColorOverride("font_pressed_color", Gold);
        button.AddThemeColorOverride("font_focus_color", GoldHover);
        button.AddThemeColorOverride("font_disabled_color", new Color(0.48f, 0.48f, 0.48f, 1f));

        button.AddThemeStyleboxOverride("normal", ButtonBox(new Color("1e1a24e8"), new Color("96773d"), 1, 14, 8));
        button.AddThemeStyleboxOverride("hover", ButtonBox(new Color("2d2536f5"), Gold, 2, 14, 8));
        button.AddThemeStyleboxOverride("pressed", ButtonBox(new Color("15121af5"), GoldPressed, 2, 14, 8));
        button.AddThemeStyleboxOverride("focus", ButtonBox(new Color("26202ef5"), GoldHover, 2, 14, 8));
        button.AddThemeStyleboxOverride("disabled", ButtonBox(new Color("161519aa"), new Color("3c3832"), 1, 14, 8));
        return button;
    }

    public static Button StyleAccent(Button button, int fontSize = 15)
    {
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeColorOverride("font_color", Cream);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", GoldHover);
        button.AddThemeColorOverride("font_focus_color", Colors.White);

        button.AddThemeStyleboxOverride("normal", ButtonBox(new Color("4f2422ee"), new Color("d97a5a"), 2, 14, 8));
        button.AddThemeStyleboxOverride("hover", ButtonBox(new Color("6b2e2af5"), new Color("f49c78"), 2, 14, 8));
        button.AddThemeStyleboxOverride("pressed", ButtonBox(new Color("3a1918f5"), new Color("c46447"), 2, 14, 8));
        button.AddThemeStyleboxOverride("focus", ButtonBox(new Color("5c2926f5"), GoldHover, 2, 14, 8));
        return button;
    }

    private static StyleBoxFlat ButtonBox(Color bg, Color border, int borderWidth, int padX, int padY) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = borderWidth,
        BorderWidthRight = borderWidth,
        BorderWidthTop = borderWidth,
        BorderWidthBottom = borderWidth + 1,
        CornerRadiusTopLeft = 7,
        CornerRadiusTopRight = 7,
        CornerRadiusBottomLeft = 7,
        CornerRadiusBottomRight = 7,
        ContentMarginLeft = padX,
        ContentMarginRight = padX,
        ContentMarginTop = padY,
        ContentMarginBottom = padY,
        ShadowColor = new Color(0f, 0f, 0f, 0.35f),
        ShadowSize = 4,
        ShadowOffset = new Vector2(0, 2)
    };

    public static Label Heading(string text, int fontSize = 28)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeColorOverride("font_color", Gold);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    public static Label Body(string text, int fontSize = 16, Color? color = null)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color ?? Cream);
        return label;
    }

    public static ProgressBar GaugeBar(Vector2 size, Color fill)
    {
        var bar = new ProgressBar { CustomMinimumSize = size, Size = size, MinValue = 0, MaxValue = 100, ShowPercentage = false };
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat
        {
            BgColor = new Color("1c1822"),
            BorderColor = new Color("5a4b32"),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        });
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat
        {
            BgColor = fill,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        });
        return bar;
    }

    public static Texture2D? LoadTexture(string resPath)
    {
        if (string.IsNullOrWhiteSpace(resPath) || !ResourceLoader.Exists(resPath))
            return null;
        return ResourceLoader.Load<Texture2D>(resPath);
    }
}
