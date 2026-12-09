using Godot;
using House.Core;

namespace House.Table;

public partial class CardView : PanelContainer
{
    public const double TravelSeconds = 0.24;

    public Card? Face { get; private set; }
    private bool _initialized;
    private Vector2 _target;
    private Tween? _motion;
    private bool _motionFrozen;

    public CardView(Card? card)
    {
        CustomMinimumSize = new Vector2(78, 110);
        Size = CustomMinimumSize;
        MouseFilter = MouseFilterEnum.Ignore;
        SetFace(card);
    }

    public bool SetFace(Card? card)
    {
        if (_initialized && Face == card)
            return false;
        _initialized = true;
        Face = card;
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        bool red = card?.Suit is CardSuit.Hearts or CardSuit.Diamonds;
        var style = new StyleBoxFlat
        {
            BgColor = card is null ? new Color("2b1e2e") : new Color("efe6d0"),
            BorderColor = new Color("d9a441"),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ShadowColor = new Color("12101a99"),
            ShadowSize = 4,
            ShadowOffset = new Vector2(2, 3)
        };
        AddThemeStyleboxOverride("panel", style);

        var content = new Control { MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };
        AddChild(content);

        Color ink = card is null ? new Color("d9a441") : red ? new Color("b03a2e") : new Color("12101a");
        if (card is not null)
        {
            AddText(Rank(card.Rank) + "\n" + Suit(card.Suit), new Vector2(4, 3), new Vector2(25, 40), 17, ink, content);
            AddText(Rank(card.Rank) + Suit(card.Suit), new Vector2(38, 83), new Vector2(36, 24), 15, ink, content);
        }
        AddText(card is null ? "◇\n◇" : Suit(card.Suit), new Vector2(21, 31), new Vector2(36, 48), card is null ? 24 : 34, ink, content);
        return true;
    }

    public void Place(Vector2 target, bool appear, bool paused, Vector2 origin, double delay = 0, bool flip = false)
    {
        bool moved = _target != target;
        _target = target;
        if (appear)
        {
            _motion?.Kill();
            _motionFrozen = false;
            Position = origin;
            Scale = flip ? new Vector2(0.12f, 1f) : Vector2.One * 0.88f;
            Modulate = new Color(1, 1, 1, flip ? 1f : 0.35f);
            PivotOffset = Size / 2;
            _motion = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            if (delay > 0)
                _motion.TweenInterval(delay);
            _motion.Chain();
            _motion.TweenProperty(this, "position", target, TravelSeconds);
            _motion.TweenProperty(this, "scale", Vector2.One, TravelSeconds);
            _motion.TweenProperty(this, "modulate:a", 1f, TravelSeconds);
        }
        else if (moved)
        {
            _motion?.Kill();
            _motionFrozen = false;
            Position = target;
            Scale = Vector2.One;
            Modulate = Colors.White;
        }
        SetPaused(paused);
    }

    public void SetPaused(bool paused)
    {
        if (_motion is null || !_motion.IsValid())
            return;
        if (paused && _motion.IsRunning())
        {
            _motion.Pause();
            _motionFrozen = true;
        }
        else if (!paused && _motionFrozen)
        {
            _motion.Play();
            _motionFrozen = false;
        }
    }

    public override void _ExitTree() => _motion?.Kill();

    private static void AddText(string text, Vector2 position, Vector2 size, int fontSize, Color ink, Control parent)
    {
        var label = new Label
        {
            Text = text,
            Position = position,
            Size = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", ink);
        parent.AddChild(label);
    }

    private static string Rank(CardRank rank) => rank switch
    {
        CardRank.Ace => "Т",
        CardRank.Jack => "В",
        CardRank.Queen => "Д",
        CardRank.King => "К",
        _ => ((int)rank).ToString()
    };

    private static string Suit(CardSuit suit) => suit switch
    {
        CardSuit.Clubs => "♣",
        CardSuit.Diamonds => "♦",
        CardSuit.Hearts => "♥",
        _ => "♠"
    };
}
