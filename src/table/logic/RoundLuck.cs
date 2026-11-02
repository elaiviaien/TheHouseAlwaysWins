using House.Core;

namespace House.Table.Logic;

public sealed record RoundLuckRules(
    int MaximumInfluencePercent, int CandidateCount, int QuietTrickGain,
    int SlotJackpotDelta, int SlotPairDelta, int SlotMissPenalty, int CoinWinDelta, int CoinLossPenalty)
{
    public void Validate()
    {
        if (MaximumInfluencePercent is < 1 or > 99 || CandidateCount < 2 || QuietTrickGain < 1
            || SlotPairDelta < 0 || SlotJackpotDelta < SlotPairDelta || SlotMissPenalty < 0
            || CoinWinDelta < 0 || CoinLossPenalty < 0)
            throw new InvalidDataException("Invalid table luck rules.");
    }
}

public readonly record struct RoundLuck(int Advantage, int Chance)
{
    public static RoundLuck From(LuckState luck, RoundLuckRules rules) =>
        new(luck.NetAdvantage, Math.Min(rules.MaximumInfluencePercent, Math.Abs(luck.NetAdvantage)));

    public bool RollsInfluence(IRandom random) => Chance > 0 && random.NextInt(100) < Chance;

    public (T Result, bool Changed) Select<T>(int count, Func<T> draw, Func<T, decimal> houseProfit)
    {
        T best = draw();
        decimal bestProfit = houseProfit(best);
        bool changed = false;
        bool favorsHouse = Advantage > 0;
        for (int index = 1; index < count; index++)
        {
            T candidate = draw();
            decimal profit = houseProfit(candidate);
            if (favorsHouse ? profit > bestProfit : profit < bestProfit)
            {
                best = candidate;
                bestProfit = profit;
                changed = true;
            }
        }
        return (best, changed);
    }

    public static BlackjackRound DealPlan(IRandom random, IReadOnlyList<decimal> stakes)
    {
        var round = new BlackjackRound(random, stakes.Count);
        for (int seat = 0; seat < stakes.Count; seat++)
            round.PlaceBet(seat, stakes[seat]);
        round.CloseBets();
        return round;
    }

    public static decimal ForecastBlackjack(IRandom random, IReadOnlyList<decimal> stakes,
        Func<SeatSnapshot, Card, ClientAction> decide)
    {
        BlackjackRound round = DealPlan(random, stakes);
        round.DealInitialCards();
        while (round.Phase == RoundPhase.ClientTurns)
        {
            RoundSnapshot snapshot = round.Snapshot();
            int seat = snapshot.ActiveSeat!.Value;
            round.Act(seat, decide(snapshot.Seats[seat], snapshot.DealerCards[0]));
        }
        while (round.Phase == RoundPhase.DealerTurn)
            round.StepDealer();
        return round.Settle().Sum(payout => payout.CasinoProfit);
    }
}
