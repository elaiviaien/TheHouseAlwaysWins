using Godot;
using House.Core;
using House.Screens;

namespace House.Table;

public partial class ShiftOverview : PanelContainer
{
    private Label _shift = null!;
    private Label _status = null!;
    private TextureRect _statusIcon = null!;
    private Label _detail = null!;
    private HBoxContainer _metrics = null!;
    private Label _profit = null!;
    private Label _earned = null!;
    private Label _wallet = null!;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("111513f7"), 20, NoirTheme.Gold));
        MouseFilter = MouseFilterEnum.Ignore;
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 10);
        AddChild(content);

        _shift = Centered(NoirTheme.Body("", 16, NoirTheme.Muted));
        content.AddChild(_shift);
        var result = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        result.AddThemeConstantOverride("separation", 8);
        _statusIcon = TableIcons.View(TableIcon.Success, NoirTheme.Gold);
        _status = Centered(NoirTheme.Heading("", 30));
        _status.AutowrapMode = TextServer.AutowrapMode.Off;
        result.AddChild(_statusIcon);
        result.AddChild(_status);
        content.AddChild(result);
        _detail = Centered(NoirTheme.Body("", 17));
        content.AddChild(_detail);

        _metrics = new HBoxContainer();
        _metrics.AddThemeConstantOverride("separation", 12);
        _profit = AddMetric("Прибуток / план", NoirTheme.Cream);
        _earned = AddMetric("Зароблено за зміну", NoirTheme.Gold);
        _wallet = AddMetric("Гаманець", NoirTheme.Cream);
        content.AddChild(_metrics);
    }

    public void ShowBriefing(string name, decimal target, int rounds, string table, bool training)
    {
        _shift.Text = $"Зміна «{name}»";
        _status.Text = $"Ціль прибутку {target:0.##}";
        _status.AddThemeColorOverride("font_color", NoirTheme.Gold);
        _statusIcon.Hide();
        _detail.Text = $"Раундів {rounds}  ·  Перший стіл: {table}";
        if (training)
            _detail.Text += "\nПідказки з’являтимуться під час гри за столом.";
        _detail.Show();
        _metrics.Hide();
    }

    public void ShowResult(string name, decimal profit, decimal target, MoneyReport report)
    {
        bool met = profit >= target;
        Color accent = met ? NoirTheme.Gold : NoirTheme.Danger;
        _shift.Text = $"Підсумок зміни «{name}»";
        _status.Text = met ? "План виконано" : "План не виконано";
        _status.AddThemeColorOverride("font_color", accent);
        _statusIcon.Texture = TableIcons.Texture(met ? TableIcon.Success : TableIcon.Warning);
        _statusIcon.Modulate = accent;
        _statusIcon.Show();
        _detail.Hide();
        _profit.Text = $"{profit:0.##} / {target:0.##}";
        _earned.Text = $"{report.Earned:+0.##;-0.##;0}";
        _wallet.Text = $"{report.ClosingWallet:0.##}";
        _metrics.Show();
    }

    private Label AddMetric(string title, Color color)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddChild(Centered(NoirTheme.Body(title, 15, NoirTheme.Muted)));
        Label value = Centered(NoirTheme.Heading("", 27));
        value.AddThemeColorOverride("font_color", color);
        column.AddChild(value);
        _metrics.AddChild(column);
        return value;
    }

    private static Label Centered(Label label)
    {
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return label;
    }
}
