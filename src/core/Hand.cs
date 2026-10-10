namespace House.Core;

public sealed class Hand
{
    private readonly List<Card> _cards = new();

    public Hand()
    {
        Cards = _cards.AsReadOnly();
    }

    public IReadOnlyList<Card> Cards { get; }
    public int Total => CalculateValue().Total;
    public bool IsSoft => CalculateValue().IsSoft;
    public bool IsBust => Total > BlackjackRules.TargetTotal;
    public bool IsBlackjack => _cards.Count == 2 && Total == BlackjackRules.TargetTotal;

    public void Add(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (_cards.Contains(card))
        {
            throw new ArgumentException("The hand already contains this card.", nameof(card));
        }

        _cards.Add(card);
    }

    private (int Total, bool IsSoft) CalculateValue()
    {
        int total = 0;
        int highAces = 0;
        foreach (Card card in _cards)
        {
            total += card.Value;
            if (card.Rank == CardRank.Ace)
            {
                highAces++;
            }
        }

        // Туз знижуємо з 11 до 1 тільки коли це рятує руку від перебору.
        while (total > BlackjackRules.TargetTotal && highAces > 0)
        {
            total -= 10;
            highAces--;
        }

        return (total, highAces > 0);
    }
}
