using House.Core;

namespace House.Core.Checks;

internal static class RoundChecks
{
    public static void PhasesAndPrivacy()
    {
        var shift = new BlackjackShift(new ShiftSettings(1, 0m, 2), new SeededRandom(13));
        var round = shift.StartRound();
        Check.Throws<InvalidOperationException>(round.DealInitialCards);
        Check.Throws<InvalidOperationException>(round.CloseBets);
        Deal(round);
        RoundSnapshot snapshot = round.Snapshot();
        Check.Equal(RoundPhase.ClientTurns, snapshot.Phase);
        Check.Equal(1, snapshot.DealerCards.Count);
        Check.True(snapshot.DealerCardHidden);
        Check.Equal<int?>(null, snapshot.DealerTotal);
        Check.Throws<InvalidOperationException>(() => round.Act(1 - snapshot.ActiveSeat!.Value, ClientAction.Hit));
        Check.Throws<ArgumentOutOfRangeException>(() => round.Act(snapshot.ActiveSeat!.Value, (ClientAction)9));
        Play(round);
        Check.Equal(1, snapshot.DealerCards.Count);
        Check.True(round.Snapshot().DealerTotal is not null);
        var allCards = round.Snapshot().Seats.SelectMany(seat => seat.Cards).Concat(round.Snapshot().DealerCards).ToArray();
        Check.Equal(allCards.Length, allCards.Distinct().Count());
        var result = shift.FinishRound();
        Check.Equal(2, result.Payouts.Count);
        Check.Throws<InvalidOperationException>(() => shift.FinishRound());
    }

    public static void ShiftProgress()
    {
        var first = new BlackjackShift(new ShiftSettings(3, 10m, 2), new SeededRandom(19));
        var second = new BlackjackShift(first.Settings, new SeededRandom(19));
        decimal sum = 0m;
        while (!first.Finished)
        {
            var round = first.StartRound();
            Check.Throws<InvalidOperationException>(() => first.StartRound());
            Deal(round);
            Play(round);
            var comparisonRound = second.StartRound();
            Deal(comparisonRound);
            Play(comparisonRound);
            RoundResult result = first.FinishRound();
            RoundResult comparison = second.FinishRound();
            sum += result.CasinoProfit;
            Check.True(result.Payouts.SequenceEqual(comparison.Payouts));
            Check.Equal(sum, first.Profit);
            Check.Throws<InvalidOperationException>(() => first.FinishRound());
        }
        Check.Equal(3, first.CompletedRounds);
        Check.Equal(sum >= first.Settings.ProfitTarget, first.MetTarget);
        Check.Throws<InvalidOperationException>(() => first.StartRound());
    }

    private static void Deal(BlackjackRound round)
    {
        round.PlaceBet(0, 5m);
        round.PlaceBet(1, 10m);
        round.CloseBets();
        round.DealInitialCards();
    }

    private static void Play(BlackjackRound round)
    {
        while (round.Snapshot().ActiveSeat is int seat)
        {
            RoundSnapshot snapshot = round.Snapshot();
            round.Act(seat, snapshot.Seats[seat].Total < 16 ? ClientAction.Hit : ClientAction.Stand);
        }
        while (round.Phase == RoundPhase.DealerTurn)
            round.StepDealer();
    }
}
