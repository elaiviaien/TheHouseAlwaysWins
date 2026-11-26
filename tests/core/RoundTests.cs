using House.Core;

namespace House.Core.Checks;

public class RoundTests
{
    [Fact]
    public void PhasesAndPrivacy()
    {
        var shift = new BlackjackShift(new ShiftSettings(1, 0m, 2), new SeededRandom(13));
        var round = shift.StartRound();
        Assert.Throws<InvalidOperationException>(round.DealInitialCards);
        Assert.Throws<InvalidOperationException>(round.CloseBets);
        Deal(round);
        RoundSnapshot snapshot = round.Snapshot();
        Assert.Equal(RoundPhase.ClientTurns, snapshot.Phase);
        Assert.Single(snapshot.DealerCards);
        Assert.True(snapshot.DealerCardHidden);
        Assert.Null(snapshot.DealerTotal);
        Assert.Throws<InvalidOperationException>(() => round.Act(1 - snapshot.ActiveSeat!.Value, ClientAction.Hit));
        Assert.Throws<ArgumentOutOfRangeException>(() => round.Act(snapshot.ActiveSeat!.Value, (ClientAction)9));
        Play(round);
        Assert.Single(snapshot.DealerCards);
        Assert.NotNull(round.Snapshot().DealerTotal);
        var allCards = round.Snapshot().Seats.SelectMany(seat => seat.Cards).Concat(round.Snapshot().DealerCards).ToArray();
        Assert.Equal(allCards.Length, allCards.Distinct().Count());
        var result = shift.FinishRound();
        Assert.Equal(2, result.Payouts.Count);
        Assert.Throws<InvalidOperationException>(() => shift.FinishRound());
    }

    [Fact]
    public void ShiftProgress()
    {
        var first = new BlackjackShift(new ShiftSettings(3, 10m, 2), new SeededRandom(19));
        var second = new BlackjackShift(first.Settings, new SeededRandom(19));
        decimal sum = 0m;
        while (!first.Finished)
        {
            var round = first.StartRound();
            Assert.Throws<InvalidOperationException>(() => first.StartRound());
            Deal(round);
            Play(round);
            var comparisonRound = second.StartRound();
            Deal(comparisonRound);
            Play(comparisonRound);
            RoundResult result = first.FinishRound();
            RoundResult comparison = second.FinishRound();
            sum += result.CasinoProfit;
            Assert.True(result.Payouts.SequenceEqual(comparison.Payouts));
            Assert.Equal(sum, first.Profit);
            Assert.Throws<InvalidOperationException>(() => first.FinishRound());
        }
        Assert.Equal(3, first.CompletedRounds);
        Assert.Equal(sum >= first.Settings.ProfitTarget, first.MetTarget);
        Assert.Throws<InvalidOperationException>(() => first.StartRound());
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
