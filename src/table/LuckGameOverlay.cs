using Godot;
using House.Clients;
using House.Screens;

namespace House.Table;

public sealed record GuestLuckChoice(int Seat, string Name, int Luck);

public partial class LuckGameOverlay : PanelContainer
{
    private const float ReelHeight = 68;
    private static readonly string[] Symbols = { "♠", "♥", "♦", "♣", "★" };

    private readonly IReadOnlyList<GuestLuckChoice> _guests = Array.Empty<GuestLuckChoice>();
    private readonly int _luckBefore;
    private readonly int _symbolCount;
    private readonly Func<SlotSpinOutcome>? _spin;
    private readonly Func<int, bool, CoinFlipOutcome>? _flip;
    private readonly List<Button> _playButtons = new();
    private readonly List<Button> _guestButtons = new();
    private readonly Label[] _reels = new Label[3];
    private readonly Label[] _nextSymbols = new Label[3];
    private GuestLuckChoice? _selectedGuest;
    private AtlasTexture _coinTexture = null!;
    private TextureRect _coin = null!;
    private Label _status = null!;
    private Label _result = null!;
    private Button _close = null!;
    private Tween? _motion;

    public event Action? Closed;
    public event Action? Played;

    public LuckGameOverlay(int luckBefore, int symbolCount, Func<SlotSpinOutcome> spin)
    {
        _luckBefore = luckBefore;
        _symbolCount = symbolCount;
        _spin = spin;
    }

    public LuckGameOverlay(IReadOnlyList<GuestLuckChoice> guests, Func<int, bool, CoinFlipOutcome> flip)
    {
        if (guests is null || guests.Count == 0)
            throw new ArgumentException("At least one seated guest is required.", nameof(guests));
        _guests = guests;
        _selectedGuest = guests[0];
        _luckBefore = _selectedGuest.Luck;
        _flip = flip;
    }

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = new Color(0.03f, 0.02f, 0.03f, 0.82f), MouseFilter = MouseFilterEnum.Ignore });
        var center = new CenterContainer();
        AddChild(center);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(640, 0) };
        panel.AddThemeStyleboxOverride("panel", NoirTheme.PanelStyle(new Color("111513fc"), 24, NoirTheme.Gold));
        center.AddChild(panel);
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 10);
        panel.AddChild(content);
        content.AddChild(NoirTheme.Heading(_spin is not null ? "Казино-автомат" : "Підкидання монетки", 29));
        _status = NoirTheme.Body(_spin is not null
            ? "Збіг на барабанах підвищує удачу круп'є."
            : CoinStatusText(_selectedGuest!), 17);
        content.AddChild(_status);

        if (_flip is not null)
            content.AddChild(BuildGuestSelector());

        var artCenter = new CenterContainer();
        content.AddChild(artCenter);
        var art = new Control { CustomMinimumSize = new Vector2(400, _spin is not null ? 320 : 246) };
        artCenter.AddChild(art);

        Texture2D texture = GD.Load<Texture2D>("res://assets/art/reference/luck-games.svg");
        if (_spin is not null)
            BuildMachine(art, texture);
        else
            BuildCoin(art, texture);

        _result = NoirTheme.Heading("", 25);
        _result.CustomMinimumSize = new Vector2(0, 32);
        content.AddChild(_result);
        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        actions.AddThemeConstantOverride("separation", 12);
        content.AddChild(actions);
        if (_spin is not null)
            AddPlay(actions, "Крутити барабани", Spin);
        else
        {
            AddPlay(actions, "Герб", () => Flip(heads: true));
            AddPlay(actions, "Решка", () => Flip(heads: false));
        }
        _close = NoirTheme.StyleSecondary(new Button { Text = "Пропустити", CustomMinimumSize = new Vector2(146, 42) });
        _close.Pressed += () => Closed?.Invoke();
        actions.AddChild(_close);
        _playButtons[0].GrabFocus();
    }

    private HBoxContainer BuildGuestSelector()
    {
        var row = new HBoxContainer { Name = "GuestChoices", Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 10);
        var group = new ButtonGroup();
        foreach (GuestLuckChoice guest in _guests)
        {
            GuestLuckChoice option = guest;
            var button = NoirTheme.StyleSecondary(new Button
            {
                Text = $"{option.Name} ({option.Luck}/100)",
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = option.Seat == _selectedGuest!.Seat,
                CustomMinimumSize = new Vector2(168, 40)
            }, 15);
            button.Pressed += () => SelectGuest(option);
            row.AddChild(button);
            _guestButtons.Add(button);
        }
        return row;
    }

    private void SelectGuest(GuestLuckChoice guest)
    {
        if (_motion is not null)
            return;
        _selectedGuest = guest;
        _status.Text = CoinStatusText(guest);
    }

    private static string CoinStatusText(GuestLuckChoice guest) =>
        $"Оберіть гостя і сторону монетки. Вгадана сторона знижує його удачу. Ціль: {guest.Name} ({guest.Luck}/100).";

    private void BuildMachine(Control art, Texture2D texture)
    {
        art.AddChild(new TextureRect
        {
            Texture = new AtlasTexture { Atlas = texture, Region = new Rect2(0, 0, 400, 320), FilterClip = true },
            MouseFilter = MouseFilterEnum.Ignore
        });
        for (int i = 0; i < _reels.Length; i++)
        {
            var window = new Control
            {
                Position = new Vector2(90 + 70 * i, 119), Size = new Vector2(62, ReelHeight),
                ClipContents = true, MouseFilter = MouseFilterEnum.Ignore
            };
            art.AddChild(window);
            _reels[i] = MakeSymbol();
            _nextSymbols[i] = MakeSymbol();
            window.AddChild(_reels[i]);
            window.AddChild(_nextSymbols[i]);
            ShowReel(i, i % _symbolCount, 0);
        }
    }

    private static Label MakeSymbol()
    {
        var label = NoirTheme.Body("", 42, NoirTheme.InkDark);
        label.AutowrapMode = TextServer.AutowrapMode.Off;
        label.Size = new Vector2(62, ReelHeight);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private void BuildCoin(Control art, Texture2D texture)
    {
        _coinTexture = new AtlasTexture { Atlas = texture, Region = new Rect2(416, 0, 144, 144), FilterClip = true };
        _coin = new TextureRect
        {
            Texture = _coinTexture, Position = new Vector2(128, 99), Size = new Vector2(144, 144),
            PivotOffset = new Vector2(72, 72), MouseFilter = MouseFilterEnum.Ignore
        };
        art.AddChild(_coin);
    }

    private void AddPlay(HBoxContainer row, string text, Action play)
    {
        var button = NoirTheme.StylePrimary(new Button { Text = text, CustomMinimumSize = new Vector2(146, 42) });
        button.Pressed += play;
        row.AddChild(button);
        _playButtons.Add(button);
    }

    private void Begin(string status)
    {
        foreach (Button button in _playButtons)
            button.Disabled = true;
        foreach (Button button in _guestButtons)
            button.Disabled = true;
        _close.Disabled = true;
        _status.Text = status;
        _motion = CreateTween();
    }

    private void Spin()
    {
        if (_motion is not null)
            return;
        Begin("Барабани крутяться…");
        SlotSpinOutcome spin = _spin!();
        int[] targets = { spin.Reel1, spin.Reel2, spin.Reel3 };
        _motion!.SetParallel();
        for (int i = 0; i < targets.Length; i++)
        {
            int reel = i;
            int steps = _symbolCount * (2 + i) + targets[i];
            _motion.TweenMethod(Callable.From<float>(phase =>
            {
                int index = (int)phase;
                ShowReel(reel, index % _symbolCount, phase - index);
            }), 0f, (float)steps, 0.75 + 0.25 * i).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
        _motion.Chain().TweenCallback(Callable.From(() => Finish(spin.Luck.LastReason, "Удача круп'є", _luckBefore, spin.Luck.DealerLuck)));
    }

    private void ShowReel(int reel, int symbol, float fraction)
    {
        _reels[reel].Text = Symbol(symbol);
        _reels[reel].Position = new Vector2(0, -ReelHeight * fraction);
        int next = (symbol + 1) % _symbolCount;
        _nextSymbols[reel].Text = Symbol(next);
        _nextSymbols[reel].Position = new Vector2(0, ReelHeight * (1 - fraction));
    }

    private static string Symbol(int value) => value < Symbols.Length ? Symbols[value] : (value + 1).ToString();

    private void Flip(bool heads)
    {
        if (_motion is not null || _selectedGuest is not { } target)
            return;
        Begin(heads
            ? $"Вибрано герб для {target.Name}. Монетка в повітрі…"
            : $"Вибрано решку для {target.Name}. Монетка в повітрі…");
        CoinFlipOutcome flip = _flip!(target.Seat, heads);
        float end = flip.Heads ? Mathf.Tau * 3 : Mathf.Tau * 3 + Mathf.Pi;
        _motion!.TweenMethod(Callable.From<float>(progress =>
        {
            float face = Mathf.Cos(end * progress);
            SetCoinSide(face >= 0);
            _coin.Scale = new Vector2(Math.Max(0.06f, Math.Abs(face)), 1);
            _coin.Position = new Vector2(128, 99 - Mathf.Sin(progress * Mathf.Pi) * 93);
        }), 0f, 1f, 1.05);
        _motion.TweenCallback(Callable.From(() => Finish(
            $"Випала {(flip.Heads ? "сторона з гербом" : "решка із зіркою")}. {(flip.Won ? "Вгадано." : "Промах.")}",
            $"Удача гостя · {target.Name}",
            target.Luck,
            flip.Luck.GuestLuck[target.Seat])));
    }

    private void SetCoinSide(bool heads)
    {
        _coinTexture.Region = new Rect2(416, heads ? 0 : 160, 144, 144);
    }

    private void Finish(string status, string label, int before, int after)
    {
        _status.Text = status;
        _result.Text = $"{label}   {before} → {after}";
        _close.Text = "До зміни";
        _close.Disabled = false;
        _close.GrabFocus();
        Played?.Invoke();
    }

    public override void _Input(InputEvent input)
    {
        if (input is not InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false })
            return;
        GetViewport().SetInputAsHandled();
        if (_motion is { } animation && animation.IsValid() && _close.Disabled)
        {
            if (animation.IsRunning())
            {
                animation.Pause();
                _result.Text = "Пауза · Esc для продовження";
            }
            else
            {
                animation.Play();
                _result.Text = "";
            }
        }
        else
            Closed?.Invoke();
    }

    public override void _ExitTree() => _motion?.Kill();
}
