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
