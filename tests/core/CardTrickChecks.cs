using House.Core;

namespace House.Core.Checks;

internal static class CardTrickChecks
{
    public static void PeekSwapAndReorder()
    {
        var deck = new CardDeck(new KeepOrderRandom());
        Card bottom = deck.PeekBottom();
        deck.MoveBottomToTop();
        Check.Equal(bottom, deck.PeekTop());
        Check.Equal(bottom, deck.Draw());

        var round = new BlackjackRound(new KeepOrderRandom(), 1);
        round.PlaceBet(0, 10m);
        round.CloseBets();
        Card topBefore = round.PeekTopCard();
        Card bottomBefore = round.PeekBottomCard();
        round.MoveBottomCardToTop();
        Check.Equal(bottomBefore, round.PeekTopCard());
        round.DealInitialCards();
        Check.Equal(bottomBefore, round.Snapshot().Seats[0].Cards[0]);
        Check.True(topBefore != bottomBefore);

        Card nextBottom = round.PeekBottomCard();
        round.ActWithBottomCard(0);
        Check.Equal(nextBottom, round.Snapshot().Seats[0].Cards[^1]);
    }
}
