using House.Core;

namespace House.Table.Logic;

public sealed record DeckSpreadConfig(double PreviewSeconds, double ExtendedBonus, int Options)
{
    public void Validate()
    {
        if (!double.IsFinite(PreviewSeconds) || PreviewSeconds is <= .2 or > 10 || !double.IsFinite(ExtendedBonus) || ExtendedBonus is < 0 or > 5
            || Options is < 2 or > 6) throw new ArgumentException("Invalid deck spread resource.");
    }
}

public enum DeckSpreadState { Preview, Choose, Correct, Wrong, Cancelled }

/// <summary>Перевірка нової колоди: віяло однієї масті без однієї карти показується коротко, потім треба назвати пропущену.</summary>
public sealed class DeckSpreadCheck
{
    private readonly double _preview;
    public CardSuit Suit { get; }
    public CardRank Missing { get; }
    public IReadOnlyList<CardRank> Spread { get; }
    public IReadOnlyList<CardRank> Options { get; }
    public DeckSpreadState State { get; private set; } = DeckSpreadState.Preview;
    public double Elapsed { get; private set; }
    public bool Paused { get; set; }
    public bool SpreadVisible => State == DeckSpreadState.Preview;
    public double PreviewRemaining => Math.Max(0, _preview - Elapsed);

    public DeckSpreadCheck(DeckSpreadConfig config, IRandom random, bool extended = false)
    {
        ArgumentNullException.ThrowIfNull(config); ArgumentNullException.ThrowIfNull(random); config.Validate();
        _preview = config.PreviewSeconds + (extended ? config.ExtendedBonus : 0);
        Suit = (CardSuit)random.NextInt(4);
        CardRank[] ranks = Enum.GetValues<CardRank>();
        Missing = ranks[random.NextInt(ranks.Length)];
        // Віяло перемішане: пропуск треба помітити, а не побачити як дірку в послідовності.
        var spread = ranks.Where(rank => rank != Missing).ToArray();
        for (int i = spread.Length - 1; i > 0; i--) { int j = random.NextInt(i + 1); (spread[i], spread[j]) = (spread[j], spread[i]); }
        Spread = Array.AsReadOnly(spread);
        // Варіанти — пропущена карта й сусіди за рангом, щоб вгадування навмання не працювало.
        var options = new List<CardRank> { Missing };
        var pool = ranks.Where(rank => rank != Missing).OrderBy(rank => Math.Abs((int)rank - (int)Missing)).ThenBy(rank => rank).ToList();
        while (options.Count < config.Options) { options.Add(pool[0]); pool.RemoveAt(0); }
        for (int i = options.Count - 1; i > 0; i--) { int j = random.NextInt(i + 1); (options[i], options[j]) = (options[j], options[i]); }
        Options = Array.AsReadOnly(options.ToArray());
    }

    public void Tick(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        if (Paused || State != DeckSpreadState.Preview) return;
        Elapsed += delta;
        if (Elapsed >= _preview) State = DeckSpreadState.Choose;
    }

    public bool Choose(int option)
    {
        if (Paused || State != DeckSpreadState.Choose || option < 0 || option >= Options.Count) return false;
        State = Options[option] == Missing ? DeckSpreadState.Correct : DeckSpreadState.Wrong; return true;
    }

    public bool Cancel()
    {
        if (Paused || State is DeckSpreadState.Correct or DeckSpreadState.Wrong or DeckSpreadState.Cancelled) return false;
        State = DeckSpreadState.Cancelled; return true;
    }
}
