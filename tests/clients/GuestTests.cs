using System.Text.Json;
using House.Clients;
using House.Core;
using House.Core.Modes;

public class GuestTests
{
    [Fact]
    public void SeededBetsRepeatAndGuestStandsAtConfiguredTotal()
    {
        var guestSettings = new GuestSettings(5, 15, 16);
        var guest = new RegularClient(guestSettings);
        var first = new SeededRandom(17);
        var second = new SeededRandom(17);
        for (int i = 0; i < 50; i++)
        {
            decimal stake = guest.ChooseStake(first);
            if (stake < 5 || stake > 15 || stake != guest.ChooseStake(second))
                throw new InvalidOperationException("Stakes must be reproducible and within the configured range.");
        }

        var cards = new[] { new Card(CardRank.Ten, CardSuit.Clubs), new Card(CardRank.Five, CardSuit.Hearts) };
        var up = new Card(CardRank.Four, CardSuit.Diamonds);
        var hand = new SeatSnapshot(0, 5m, cards, 15);
        if (guest.Decide(hand, up) != ClientAction.Hit || guest.Decide(hand with { Total = 16 }, up) != ClientAction.Stand)
            throw new InvalidOperationException("The guest must stop at the configured total.");
    }

    [Fact]
    public void OtherTableBetsStayWithinGuestLimits()
    {
        var guestSettings = new GuestSettings(5, 15, 16);
        var roster = Load<ShiftGuestRoster>("shift-guests.json");
        TableBetSettings tableBets = roster.ForShift(0).TableBets;
        var rouletteBet = GuestTableBets.ChooseRouletteBet(guestSettings, tableBets, new SeededRandom(21));
        var diceBet = GuestTableBets.ChooseDiceBet(guestSettings, tableBets, new SeededRandom(21));
        if (rouletteBet.Stake is < 5 or > 15 || diceBet.Stake is < 5 or > 15)
            throw new InvalidOperationException("Multi-table guest bets must stay within configured stake bounds.");
    }

    [Fact]
    public void LuckGamesGiveAReasonForTheChange()
    {
        var luckConfig = Load<LuckConfig>("luck.json");
        var luck = new LuckState(luckConfig);
        var luckGames = Load<LuckGamesSettings>("luck-games.json");
        var spin = LuckMinigameEffects.SpinSlotMachine(luck, LuckTarget.Dealer, luckGames, new SeededRandom(13));
        var flip = LuckMinigameEffects.FlipCoin(luck, LuckTarget.Guests, guessHeads: true, luckGames, new SeededRandom(13));
        if (string.IsNullOrWhiteSpace(spin.Luck.LastReason) || string.IsNullOrWhiteSpace(flip.Luck.LastReason))
            throw new InvalidOperationException("Luck minigames must update luck with a readable reason.");
    }

    [Fact]
    public void FailedTrickResetsTheStreakBonus()
    {
        var luckConfig = Load<LuckConfig>("luck.json");
        var streakLuck = new LuckState(luckConfig);
        streakLuck.RecordDealerMinigame(success: true);
        streakLuck.RecordDealerMinigame(success: true);
        var streakBonus = LuckStreakBonus.Calculate(streakLuck.Snapshot(), baseTipPerStreak: 2m);
        if (streakBonus.Streak != 2 || streakBonus.Multiplier != 2m || streakBonus.BonusTips != 8m)
            throw new InvalidOperationException("Luck streak bonus must scale with active streak multiplier.");
        streakLuck.RecordDealerMinigame(success: false);
        if (LuckStreakBonus.Calculate(streakLuck.Snapshot(), baseTipPerStreak: 2m).BonusTips != 0m)
            throw new InvalidOperationException("Failed trick must reset streak bonus to zero.");
    }

    [Fact]
    public void LuckMovesTowardEvenAfterRoundAndShift()
    {
        var luckConfig = Load<LuckConfig>("luck.json");
        var luckBalance = Load<ShiftLuckBalance>("shift-balance.json");
        var balanceSettings = luckBalance.ForShift(0);
        var balancedLuck = new LuckState(luckConfig);
        balancedLuck.ApplyModifier(dealerDelta: 30, clientDelta: -20, reason: "Тестовий зсув удачі.");
        var afterRound = ShiftBalanceRules.ApplyRoundEquilibrium(balancedLuck, balanceSettings);
        if (afterRound.DealerLuck != 72 || afterRound.ClientLuck != 38)
            throw new InvalidOperationException("Round equilibrium must pull dealer and client luck toward 50 by configured steps.");
        var afterShift = ShiftBalanceRules.ApplyShiftTransition(balancedLuck, balanceSettings);
        if (afterShift.DealerLuck != 61 || afterShift.ClientLuck != 44)
            throw new InvalidOperationException("Shift transition must preserve configured carryover percentage.");
    }

    [Fact]
    public void LuckChangesFollowTheTargetGuest()
    {
        var luckConfig = Load<LuckConfig>("luck.json");
        var luckGames = Load<LuckGamesSettings>("luck-games.json");
        var luckBalance = Load<ShiftLuckBalance>("shift-balance.json");
        var balanceSettings = luckBalance.ForShift(0);
        var tableLuck = new LuckState(luckConfig, guestCount: 2);
        var seatFlip = LuckMinigameEffects.FlipCoin(tableLuck, LuckTarget.Guests, guessHeads: true, luckGames, new SeededRandom(13), guestSeat: 1);
        int flipDelta = seatFlip.Won ? -luckGames.CoinFlipWinDelta : luckGames.CoinFlipLossPenalty;
        Assert.Equal(50, seatFlip.Luck.GuestLuck[0]);
        Assert.Equal(50 + flipDelta, seatFlip.Luck.GuestLuck[1]);
        Assert.EndsWith("Гість 2.", seatFlip.Luck.LastReason);
        var seatSpin = LuckMinigameEffects.SpinSlotMachine(tableLuck, LuckTarget.Guests, luckGames, new SeededRandom(5), guestSeat: 0);
        Assert.True(seatSpin.Luck.GuestLuck[0] != 50 && seatSpin.Luck.GuestLuck[1] == 50 + flipDelta);
        Assert.ThrowsAny<ArgumentException>(() => LuckMinigameEffects.FlipCoin(tableLuck, LuckTarget.Dealer, true, luckGames, new SeededRandom(1), guestSeat: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => LuckMinigameEffects.SpinSlotMachine(tableLuck, LuckTarget.Guests, luckGames, new SeededRandom(1), guestSeat: 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => LuckMinigameEffects.FlipCoin(tableLuck, (LuckTarget)99, true, luckGames, new SeededRandom(1)));

        tableLuck.ApplyGuestModifiers(0, new[] { 70 - tableLuck.LuckOfGuest(0), 30 - tableLuck.LuckOfGuest(1) }, "Тестовий розкид удачі гостей.");
        var guestRound = ShiftBalanceRules.ApplyRoundEquilibrium(tableLuck, balanceSettings);
        Assert.True(guestRound.GuestLuck.SequenceEqual(new[] { 62, 38 }));
        var guestShift = ShiftBalanceRules.ApplyShiftTransition(tableLuck, balanceSettings);
        Assert.True(guestShift.GuestLuck.SequenceEqual(new[] { 56, 44 }));
        tableLuck.SeatGuests(3, "Тест: за стіл сів третій гість.");
        Assert.True(tableLuck.GuestLuck.SequenceEqual(new[] { 56, 44, 50 }));
    }

    [Fact]
    public void ThreeShiftSimulationRepeatsWithSameSeed()
    {
        var roster = Load<ShiftGuestRoster>("shift-guests.json");
        var luckConfig = Load<LuckConfig>("luck.json");
        var luckBalance = Load<ShiftLuckBalance>("shift-balance.json");
        var simulation = Load<ShiftSimulationSettings>("simulation.json");
        var samplesA = ShiftGuestAnalytics.SimulateShifts(roster, luckConfig, luckBalance, simulation, new SeededRandom(77));
        var samplesB = ShiftGuestAnalytics.SimulateShifts(roster, luckConfig, luckBalance, simulation, new SeededRandom(77));
        Assert.True(samplesA.SequenceEqual(samplesB));
        Assert.True(samplesA.Count == 3 && samplesA[2].MaxStakeSeen <= 35 && samplesA[0].MinStakeSeen >= 5
            && samplesA.All(s => s.EndingDealerLuck is >= 0 and <= 100 && s.EndingClientLuck is >= 0 and <= 100));
    }

    [Fact]
    public void GuestSettingsMatchTheCampaignAndRejectInvalidValues()
    {
        var roster = Load<ShiftGuestRoster>("shift-guests.json");
        var luckBalance = Load<ShiftLuckBalance>("shift-balance.json");
        var luckGames = Load<LuckGamesSettings>("luck-games.json");
        TableBetSettings tableBets = roster.ForShift(0).TableBets;
        var regularGuest = Load<GuestSettings>("regular-guest.json");
        regularGuest.Validate();
        var progression = Load<ShiftProgressionConfig>("core-shifts.json");
        Assert.Equal(progression.Shifts.Length, roster.Shifts.Length);
        Assert.Equal(progression.Shifts.Length, luckBalance.Shifts.Length);
        for (int shift = 0; shift < progression.Shifts.Length; shift++)
        {
            Assert.Equal(progression.ForShift(shift).GuestCount, roster.ForShift(shift).Guests.Length);
            Assert.Equal(100, roster.ForShift(shift).TableBets.RouletteWeights.Sum(entry => entry.Weight));
            if (shift == 0)
                continue;
            Assert.True(roster.ForShift(shift).Guests.Min(g => g.MinimumStake) > roster.ForShift(shift - 1).Guests.Min(g => g.MinimumStake));
            Assert.True(roster.ForShift(shift).Guests.Max(g => g.MaximumStake) > roster.ForShift(shift - 1).Guests.Max(g => g.MaximumStake));
            Assert.True(luckBalance.ForShift(shift).RoundDealerDecay > luckBalance.ForShift(shift - 1).RoundDealerDecay);
            Assert.True(luckBalance.ForShift(shift).ShiftLuckCarryoverPercent < luckBalance.ForShift(shift - 1).ShiftLuckCarryoverPercent);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => roster.ForShift(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => roster.ForShift(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => luckBalance.ForShift(3));
        Assert.ThrowsAny<ArgumentException>(() => new TableBetSettings(101, tableBets.RouletteWeights).Validate());
        Assert.ThrowsAny<ArgumentException>(() => new TableBetSettings(10, new[] { new RouletteBetWeight("Moon", 1) }).Validate());
        Assert.ThrowsAny<ArgumentException>(() => (luckGames with { SlotSymbolCount = 1 }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => regularGuest.PickStake(new BrokenRandom()));
    }

    [Fact]
    public void BetFrequenciesMatchEachShift()
    {
        var roster = Load<ShiftGuestRoster>("shift-guests.json");
        const int Samples = 20000;
        for (int shift = 0; shift < roster.Shifts.Length; shift++)
        {
            ShiftGuests table = roster.ForShift(shift);
            IRandom random = new SeededRandom(500 + shift);
            GuestSettings player = table.Guests[0].ToSettings();
            int doubles = 0;
            var counts = new Dictionary<RouletteBetType, int>();
            for (int i = 0; i < Samples; i++)
            {
                RouletteBet bet = GuestTableBets.ChooseRouletteBet(player, table.TableBets, random);
                Assert.True(bet.Number is >= 0 and <= 36 && (bet.Type == RouletteBetType.Number || bet.Number == 0));
                counts[bet.Type] = counts.GetValueOrDefault(bet.Type) + 1;
                if (GuestTableBets.ChooseDiceBet(player, table.TableBets, random).DoubleBet)
                    doubles++;
            }
            Assert.True(Math.Abs(doubles * 100.0 / Samples - table.TableBets.DiceDoublePercent) < 1.5);
            foreach (RouletteBetWeight entry in table.TableBets.RouletteWeights)
                Assert.True(Math.Abs(counts[entry.BetType] * 100.0 / Samples - entry.Weight) < 1.5);
        }
    }

    [Fact]
    public void HonestBlackjackCanMeetTheTargetInEveryShift()
    {
        var roster = Load<ShiftGuestRoster>("shift-guests.json");
        var progression = Load<ShiftProgressionConfig>("core-shifts.json");
        const int Seeds = 10000;
        for (int shift = 0; shift < roster.Shifts.Length; shift++)
        {
            var result = PlayHonestShifts(shift);
            if (shift == 0)
                Assert.Equal(result, PlayHonestShifts(shift));
            Assert.True(result.Passed > Seeds * 35 / 100 && result.Passed < Seeds * 60 / 100);
        }

        (int Passed, decimal Profit) PlayHonestShifts(int shiftIndex)
        {
            RegularClient[] guests = roster.ForShift(shiftIndex).Guests.Select(g => new RegularClient(g.ToSettings())).ToArray();
            int passed = 0;
            decimal total = 0m;
            for (int seed = 0; seed < Seeds; seed++)
            {
                var shift = new BlackjackShift(progression.ForShift(shiftIndex), new SeededRandom(seed));
                IRandom bets = new SeededRandom(~seed);
                while (!shift.Finished)
                {
                    BlackjackRound round = shift.StartRound();
                    for (int seat = 0; seat < guests.Length; seat++)
                        round.PlaceBet(seat, guests[seat].ChooseStake(bets));
                    round.CloseBets();
                    round.DealInitialCards();
                    while (round.Phase == RoundPhase.ClientTurns)
                    {
                        RoundSnapshot snapshot = round.Snapshot();
                        int seat = snapshot.ActiveSeat!.Value;
                        round.Act(seat, guests[seat].Decide(snapshot.Seats[seat], snapshot.DealerCards[0]));
                    }
                    while (round.Phase == RoundPhase.DealerTurn)
                        round.StepDealer();
                    shift.FinishRound();
                }
                total += shift.Profit;
                if (shift.MetTarget)
                    passed++;
            }
            return (passed, total);
        }
    }

    private static T Load<T>(string file) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", file)))
        ?? throw new InvalidOperationException($"Empty configuration: {file}");

    private sealed class BrokenRandom : IRandom
    {
        public int NextInt(int exclusiveMax) => exclusiveMax;
    }
}
