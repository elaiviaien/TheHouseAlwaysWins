using House.Core;

namespace House.Core.Checks;

internal static class SettlementChecks
{
    public static void Payouts()
    {
        Hand dealer = HandOf(CardRank.Ten, CardRank.Eight);
        var cases = new[]
        {
            (HandOf(CardRank.Ten, CardRank.Seven), HandOutcome.Loss, 0m),
            (HandOf(CardRank.Ten, CardRank.Eight), HandOutcome.Push, 5m),
            (HandOf(CardRank.Ten, CardRank.Nine), HandOutcome.Win, 10m),
            (HandOf(CardRank.Ace, CardRank.King), HandOutcome.Blackjack, 12.5m)
        };
        foreach (var (hand, outcome, returned) in cases)
        {
            Settlement result = Settlement.Calculate(0, 5m, hand, dealer);
            Check.Equal(outcome, result.Outcome);
            Check.Equal(returned, result.Returned);
            Check.Equal(0m, result.PlayerProfit + result.CasinoProfit);
        }

        Check.Equal(0.025m, Settlement.Calculate(0, 0.01m, HandOf(CardRank.Ace, CardRank.King), dealer).Returned);
        Check.Throws<ArgumentOutOfRangeException>(() => Settlement.ValidateStake(0));
        Check.Throws<ArgumentOutOfRangeException>(() => Settlement.ValidateStake(-1));
        Check.Throws<ArgumentOutOfRangeException>(() => Settlement.ValidateStake(0.001m));
    }

    private static Hand HandOf(params CardRank[] ranks)
    {
        var hand = new Hand();
        for (int index = 0; index < ranks.Length; index++)
        {
            hand.Add(new Card(ranks[index], (CardSuit)index));
        }
        return hand;
    }
}
