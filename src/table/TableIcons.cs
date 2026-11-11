using Godot;

namespace House.Table;

internal enum TableIcon
{
    Slot, Coin, Exit, Rim, Dice, Power, Success, Warning,
    Profit, Wallet, Luck, Rounds, Reorder, Peek, Swap, Magnet, Target, Pause, Play
}

internal static class TableIcons
{
    // The atlas stores one square per TableIcon in enum order.
    private const int Cell = 32;

    public static Texture2D Texture(TableIcon icon) => new AtlasTexture
    {
        Atlas = GD.Load<Texture2D>("res://assets/art/reference/table-icons.svg"),
        Region = new Rect2((int)icon * Cell, 0, Cell, Cell),
        FilterClip = true
    };

    public static void Set(Button button, TableIcon icon, Color tint)
    {
        button.Icon = Texture(icon);
        button.AddThemeConstantOverride("icon_max_width", 22);
        button.AddThemeConstantOverride("h_separation", 8);
        button.AddThemeColorOverride("icon_normal_color", tint);
        button.AddThemeColorOverride("icon_hover_color", tint);
        button.AddThemeColorOverride("icon_pressed_color", tint);
        button.AddThemeColorOverride("icon_focus_color", tint);
    }

    public static TextureRect View(TableIcon icon, Color color) => new()
    {
        Texture = TableIcons.Texture(icon),
        CustomMinimumSize = new Vector2(24, 24),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        Modulate = color,
        MouseFilter = Control.MouseFilterEnum.Ignore
    };
}
