using Godot;

namespace House.Screens;

public static class NoirTheme
{
    public static readonly Color FeltBg = new(0.075f, 0.125f, 0.105f, 1f);
    public static readonly Color CardBg = new(0.11f, 0.155f, 0.135f, 1f);
    public static readonly Color Gold = new(0.91f, 0.75f, 0.45f, 1f);
    public static readonly Color Muted = new(0.75f, 0.78f, 0.75f, 1f);
    public static readonly Color Danger = new(0.92f, 0.42f, 0.36f, 1f);

    public static StyleBoxFlat PanelStyle(Color? bg = null, int padding = 24) => new()
    {
        BgColor = bg ?? FeltBg,
        ContentMarginLeft = padding,
        ContentMarginRight = padding,
        ContentMarginTop = padding,
        ContentMarginBottom = padding,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomLeft = 6,
        CornerRadiusBottomRight = 6,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        BorderColor = new Color(0.32f, 0.28f, 0.18f, 0.8f)
    };

    public static void StyleFullScreen(PanelContainer panel, int padding = 24)
    {
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", PanelStyle(FeltBg, padding));
    }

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
        if (color is Color c)
            label.AddThemeColorOverride("font_color", c);
        return label;
    }

    public static Texture2D? LoadTexture(string resPath)
    {
        if (string.IsNullOrWhiteSpace(resPath) || !ResourceLoader.Exists(resPath))
            return null;
        return ResourceLoader.Load<Texture2D>(resPath);
    }
}
