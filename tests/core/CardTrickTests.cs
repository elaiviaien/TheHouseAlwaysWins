using House.Core;

namespace House.Core.Checks;

public class CardTrickTests
{
    [Fact]
    public void PeekSwapAndReorder()
    {
        var deck = new CardDeck(new KeepOrderRandom());
        Card bottom = deck.PeekBottom();
        deck.MoveBottomToTop();
        Assert.Equal(bottom, deck.PeekTop());
        Assert.Equal(bottom, deck.Draw());

        var round = new BlackjackRound(new KeepOrderRandom(), 1);
        round.PlaceBet(0, 10m);
        round.CloseBets();
        Card topBefore = round.PeekTopCard();
        Card bottomBefore = round.PeekBottomCard();
        round.MoveBottomCardToTop();
        Assert.Equal(bottomBefore, round.PeekTopCard());
        round.DealInitialCards();
        Assert.Equal(bottomBefore, round.Snapshot().Seats[0].Cards[0]);
        Assert.True(topBefore != bottomBefore);

        Card nextBottom = round.PeekBottomCard();
        round.ActWithBottomCard(0);
        Assert.Equal(nextBottom, round.Snapshot().Seats[0].Cards[^1]);
    }
}
