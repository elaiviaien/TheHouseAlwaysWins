using Godot;
using House.Screens;

namespace House.Table;

public partial class TableHud : HBoxContainer
{
    private Label _rounds = null!;
    private Label _profit = null!;
    private Label _wallet = null!;
    private Label _luck = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 22);
        _rounds = AddMetric(TableIcon.Rounds, "Раунди", NoirTheme.Cream);
        _profit = AddMetric(TableIcon.Profit, "Прибуток / план", NoirTheme.Gold);
        _wallet = AddMetric(TableIcon.Wallet, "Гаманець", NoirTheme.Cream);
        _luck = AddMetric(TableIcon.Luck, "Удача круп'є", NoirTheme.Gold);
    }

    private Label AddMetric(TableIcon icon, string title, Color color)
    {
        var item = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        item.AddThemeConstantOverride("separation", 7);
        item.AddChild(TableIcons.View(icon, color));
        var text = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 0);
        var name = NoirTheme.Body(title, 16, NoirTheme.Muted);
        name.AutowrapMode = TextServer.AutowrapMode.Off;
        text.AddChild(name);
        var value = NoirTheme.Body("", 20, color);
        value.AutowrapMode = TextServer.AutowrapMode.Off;
        text.AddChild(value);
        item.AddChild(text);
        AddChild(item);
        return value;
    }

    public void ShowValues(int rounds, int limit, decimal profit, decimal target, decimal wallet, int luck, decimal multiplier)
    {
        _rounds.Text = $"{rounds}/{limit}";
        _profit.Text = $"{profit:0.##} / {target:0.##}";
        _wallet.Text = $"{wallet:0.##}";
        _luck.Text = $"{luck}/100  ×{multiplier:0.##}";
    }
}
