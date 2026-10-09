using House.Clients;
using House.Core;

var guest = new RegularClient(new GuestSettings(5, 15, 16));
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
