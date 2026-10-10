namespace House.Core;

public enum HandOutcome
{
    Loss,
    Push,
    Win,
    Blackjack
}

public static class BlackjackRules
{
    public const int TargetTotal = 21;
    public const int DealerStandTotal = 17;

    public static bool ShouldDealerHit(Hand dealer)
    {
        ArgumentNullException.ThrowIfNull(dealer);
        EnsureDealt(dealer);
        return dealer.Total < DealerStandTotal;
    }

    public static HandOutcome GetOutcome(Hand player, Hand dealer)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(dealer);
        EnsureDealt(player);
        EnsureDealt(dealer);

        if (player.IsBust)
        {
            return HandOutcome.Loss;
        }

        if (player.IsBlackjack)
        {
            return dealer.IsBlackjack ? HandOutcome.Push : HandOutcome.Blackjack;
        }

        if (dealer.IsBlackjack)
        {
            return HandOutcome.Loss;
        }

        if (dealer.IsBust || player.Total > dealer.Total)
        {
            return HandOutcome.Win;
        }

        return player.Total == dealer.Total ? HandOutcome.Push : HandOutcome.Loss;
    }

    private static void EnsureDealt(Hand hand)
    {
        if (hand.Cards.Count < 2)
        {
            throw new InvalidOperationException("The initial hand has not been dealt.");
        }
    }
}
