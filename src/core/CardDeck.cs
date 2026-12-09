namespace House.Core;

public sealed class CardDeck
{
    private readonly List<Card> _cards;

    public CardDeck(IRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        _cards = new List<Card>();

        foreach (CardSuit suit in Enum.GetValues<CardSuit>())
        {
            foreach (CardRank rank in Enum.GetValues<CardRank>())
            {
                _cards.Add(new Card(rank, suit));
            }
        }

        for (int index = _cards.Count - 1; index > 0; index--)
        {
            int otherIndex = random.NextInt(index + 1);
            if (otherIndex < 0 || otherIndex > index)
            {
                throw new ArgumentOutOfRangeException(nameof(random), "IRandom returned an index outside its bound.");
            }

            (_cards[index], _cards[otherIndex]) = (_cards[otherIndex], _cards[index]);
        }
    }

    public int RemainingCount => _cards.Count;

    internal bool Contains(Card card) => _cards.Contains(card);

    public Card Draw()
    {
        EnsureNotEmpty();
        Card card = _cards[0];
        _cards.RemoveAt(0);
        return card;
    }

    public Card PeekTop()
    {
        EnsureNotEmpty();
        return _cards[0];
    }

    public Card PeekBottom()
    {
        EnsureNotEmpty();
        return _cards[^1];
    }

    public Card DrawBottom()
    {
        EnsureNotEmpty();
        Card card = _cards[^1];
        _cards.RemoveAt(_cards.Count - 1);
        return card;
    }

    public void MoveBottomToTop()
    {
        EnsureNotEmpty();
        if (_cards.Count == 1)
            return;
        Card card = _cards[^1];
        _cards.RemoveAt(_cards.Count - 1);
        _cards.Insert(0, card);
    }

    private void EnsureNotEmpty()
    {
        if (_cards.Count == 0)
        {
            throw new InvalidOperationException("The deck is empty.");
        }
    }
}
