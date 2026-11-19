using House.Clients;
using House.Core;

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
Console.WriteLine("PASS: seeded stakes and guest decisions");

var rouletteBet = GuestTableBets.ChooseRouletteBet(guestSettings, new SeededRandom(21));
var diceBet = GuestTableBets.ChooseDiceBet(guestSettings, new SeededRandom(21));
if (rouletteBet.Stake is < 5 or > 15 || diceBet.Stake is < 5 or > 15)
    throw new InvalidOperationException("Multi-table guest bets must stay within configured stake bounds.");
Console.WriteLine("PASS: regular guest multi-table bets for roulette and dice");

var luckConfig = new LuckConfig(50, 50, 0, 100, 0, 0, 8, 6, 10, 12, 2, 3);
var luck = new LuckState(luckConfig);
var luckGames = new LuckGamesSettings(15, 8, 6, 10, 8);
var spin = LuckMinigameEffects.SpinSlotMachine(luck, LuckTarget.Dealer, luckGames, new SeededRandom(13));
var flip = LuckMinigameEffects.FlipCoin(luck, LuckTarget.Guests, guessHeads: true, luckGames, new SeededRandom(13));
if (string.IsNullOrWhiteSpace(spin.Luck.LastReason) || string.IsNullOrWhiteSpace(flip.Luck.LastReason))
    throw new InvalidOperationException("Luck minigames must update luck with a readable reason.");
Console.WriteLine("PASS: slot machine and coin flip luck modifiers");

var roster = new ShiftGuestRoster(new[]
{
    new GuestSettings(5, 15, 16),
    new GuestSettings(10, 25, 17),
    new GuestSettings(15, 35, 17)
});
if (roster.ForShift(0).MinimumStake != 5 || roster.ForShift(2).MaximumStake != 35)
    throw new InvalidOperationException("Shift guest roster must scale stakes across shifts.");

var streakLuck = new LuckState(luckConfig);
streakLuck.RecordDealerMinigame(success: true);
streakLuck.RecordDealerMinigame(success: true);
var streakBonus = LuckStreakBonus.Calculate(streakLuck.Snapshot(), baseTipPerStreak: 2m);
if (streakBonus.Streak != 2 || streakBonus.Multiplier != 2m || streakBonus.BonusTips != 8m)
    throw new InvalidOperationException("Luck streak bonus must scale with active streak multiplier.");
streakLuck.RecordDealerMinigame(success: false);
if (LuckStreakBonus.Calculate(streakLuck.Snapshot(), baseTipPerStreak: 2m).BonusTips != 0m)
    throw new InvalidOperationException("Failed trick must reset streak bonus to zero.");
Console.WriteLine("PASS: shift guest roster and luck streak bonus");

var attentionConfig = new AttentionConfig(Maximum: 100, WatchingThreshold: 35, AlertThreshold: 70, QuietDelta: 8, VisibleDelta: 24);
var attention = new ClientAttention(attentionConfig);
var quiet = attention.RegisterTrick("t-1", visible: false);
var replay = attention.RegisterTrick("t-1", visible: false);
if (quiet.Signal != ClientAttentionSignal.Relaxed || !replay.Replayed || attention.Suspicion != 8)
    throw new InvalidOperationException("Client attention must stay deterministic and ignore replayed event IDs.");
attention.RegisterTrick("t-2", visible: true);
attention.RegisterTrick("t-3", visible: true);
if (attention.Signal != ClientAttentionSignal.WatchingHands || attention.Suspicion != 56)
    throw new InvalidOperationException("Visible tricks must escalate guest attention to WatchingHands.");
attention.RegisterTrick("t-4", visible: true);
if (attention.Signal != ClientAttentionSignal.Suspicious || attention.CoolDown(20) != 20 || attention.Suspicion != 60)
    throw new InvalidOperationException("Attention threshold and cooldown failed.");
Console.WriteLine("PASS: regular guest attention meter and escalation thresholds");

var balanceSettings = new ShiftBalanceSettings(RoundDealerDecay: 8, RoundClientRecovery: 8, EquilibriumLuck: 50, ShiftLuckCarryoverPercent: 50);
var balancedLuck = new LuckState(luckConfig);
balancedLuck.ApplyModifier(dealerDelta: 30, clientDelta: -20, reason: "Тестовий зсув удачі.");
var afterRound = ShiftBalanceRules.ApplyRoundEquilibrium(balancedLuck, balanceSettings);
if (afterRound.DealerLuck != 72 || afterRound.ClientLuck != 38)
    throw new InvalidOperationException("Round equilibrium must pull dealer and client luck toward 50 by configured steps.");
var afterShift = ShiftBalanceRules.ApplyShiftTransition(balancedLuck, balanceSettings);
if (afterShift.DealerLuck != 61 || afterShift.ClientLuck != 44)
    throw new InvalidOperationException("Shift transition must preserve configured carryover percentage.");
Console.WriteLine("PASS: multi-shift luck equilibrium and shift transition");

var samplesA = ShiftGuestAnalytics.SimulateThreeShifts(roster, luckConfig, balanceSettings, new SeededRandom(77));
var samplesB = ShiftGuestAnalytics.SimulateThreeShifts(roster, luckConfig, balanceSettings, new SeededRandom(77));
if (samplesA.Count != 3 || samplesA[0].AverageStake != samplesB[0].AverageStake
    || samplesA[2].MaxStakeSeen > 35 || samplesA[0].MinStakeSeen < 5
    || samplesA.Any(s => s.EndingDealerLuck is < 0 or > 100 || s.EndingClientLuck is < 0 or > 100))
    throw new InvalidOperationException("Three-shift guest analytics must be deterministic and stay within bounds.");
Console.WriteLine("PASS: deterministic three-shift guest and luck analytics");

if (Load<AttentionConfig>("attention.json") != attentionConfig || Load<ShiftBalanceSettings>("shift-balance.json") != balanceSettings)
    throw new InvalidOperationException("Shipped guest configs must load with the same values as the checked settings.");
Console.WriteLine("PASS: shipped attention and shift balance configs load case-sensitively");

// Без нечутливості до регістру, як читає конфіги FirstTable.
static T Load<T>(string file) =>
    System.Text.Json.JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", file)))
    ?? throw new InvalidOperationException($"Empty configuration: {file}");
