namespace House.Core;

public sealed record Settlement(int Seat, HandOutcome Outcome, decimal Stake, decimal Returned)
{
    public decimal PlayerProfit => Returned - Stake;
    public decimal CasinoProfit => -PlayerProfit;

    public static Settlement Calculate(int seat, decimal stake, Hand player, Hand dealer)
    {
        ValidateStake(stake);
        HandOutcome outcome = BlackjackRules.GetOutcome(player, dealer);
        decimal returned = outcome switch
        {
            HandOutcome.Loss => 0m,
            HandOutcome.Push => stake,
            HandOutcome.Win => stake * 2m,
            HandOutcome.Blackjack => stake * 2.5m,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        };
        return new Settlement(seat, outcome, stake, returned);
    }

    public static void ValidateStake(decimal stake)
    {
        if (stake <= 0 || decimal.Round(stake, 2) != stake)
        {
            throw new ArgumentOutOfRangeException(nameof(stake), "Stake must be positive with at most two decimal places.");
        }
    }
}
