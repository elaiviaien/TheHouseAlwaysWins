namespace House.Core;

public enum CardSuit
{
    Clubs,
    Diamonds,
    Hearts,
    Spades
}

public enum CardRank
{
    Ace = 1,
    Two,
    Three,
    Four,
    Five,
    Six,
    Seven,
    Eight,
    Nine,
    Ten,
    Jack,
    Queen,
    King
}

public sealed record Card
{
    public Card(CardRank rank, CardSuit suit)
    {
        if (!Enum.IsDefined(rank))
        {
            throw new ArgumentOutOfRangeException(nameof(rank));
        }

        if (!Enum.IsDefined(suit))
        {
            throw new ArgumentOutOfRangeException(nameof(suit));
        }

        Rank = rank;
        Suit = suit;
    }

    public CardRank Rank { get; }
    public CardSuit Suit { get; }
    public int Value => Rank == CardRank.Ace ? 11 : Math.Min((int)Rank, 10);
}
