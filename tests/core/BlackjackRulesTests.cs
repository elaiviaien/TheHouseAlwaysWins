using House.Core;

namespace House.Core.Checks;

public class BlackjackRulesTests
{
    [Fact]
    public void CardValues()
    {
        (CardRank Rank, int Value)[] values =
        {
            (CardRank.Ace, 11), (CardRank.Two, 2), (CardRank.Three, 3),
            (CardRank.Four, 4), (CardRank.Five, 5), (CardRank.Six, 6),
            (CardRank.Seven, 7), (CardRank.Eight, 8), (CardRank.Nine, 9),
            (CardRank.Ten, 10), (CardRank.Jack, 10), (CardRank.Queen, 10), (CardRank.King, 10)
        };
        foreach (var test in values)
        {
            Assert.Equal(test.Value, new Card(test.Rank, CardSuit.Clubs).Value);
        }

        Assert.Equal(new Card(CardRank.Ace, CardSuit.Clubs), new Card(CardRank.Ace, CardSuit.Clubs));
        Assert.True(new Card(CardRank.Ace, CardSuit.Clubs) != new Card(CardRank.Ace, CardSuit.Spades));
    }

    [Fact]
    public void InvalidCards()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Card((CardRank)0, CardSuit.Clubs));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Card((CardRank)14, CardSuit.Clubs));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Card(CardRank.Ace, (CardSuit)4));
    }

    [Fact]
    public void DeckContents()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            var deck = new CardDeck(new SeededRandom(seed));
            var drawn = new HashSet<Card>();
            for (int remaining = 52; remaining > 0; remaining--)
            {
                Assert.Equal(remaining, deck.RemainingCount);
                Assert.True(drawn.Add(deck.Draw()));
            }

            Assert.Equal(0, deck.RemainingCount);
            foreach (CardSuit suit in Enum.GetValues<CardSuit>())
            {
                foreach (CardRank rank in Enum.GetValues<CardRank>())
                {
                    Assert.Contains(new Card(rank, suit), drawn);
                }
            }
        }
    }

    [Fact]
    public void RepeatableShuffle()
    {
        var first = new CardDeck(new SeededRandom(12345));
        var second = new CardDeck(new SeededRandom(12345));
        var different = new CardDeck(new SeededRandom(54321));
        bool hasDifference = false;
        while (first.RemainingCount > 0)
        {
            Card card = first.Draw();
            Assert.Equal(card, second.Draw());
            hasDifference |= card != different.Draw();
        }

        Assert.True(hasDifference);
    }

    [Fact]
    public void InjectedRandom()
    {
        var random = new KeepOrderRandom();
        var deck = new CardDeck(random);
        Assert.Equal(new Card(CardRank.Ace, CardSuit.Clubs), deck.Draw());
        Assert.Equal(new Card(CardRank.King, CardSuit.Spades), deck.PeekBottom());
        Assert.True(random.Bounds.SequenceEqual(Enumerable.Range(2, 51).Reverse()));
    }

    [Fact]
    public void PeekDoesNotDraw()
    {
        var deck = new CardDeck(new SeededRandom(12345));
        var untouched = new CardDeck(new SeededRandom(12345));
        Card bottom = deck.PeekBottom();
        Assert.Equal(bottom, deck.PeekBottom());
        Assert.Equal(52, deck.RemainingCount);
        for (int index = 0; index < 51; index++)
        {
            Assert.Equal(untouched.Draw(), deck.Draw());
            Assert.Equal(bottom, deck.PeekBottom());
        }

        Assert.Equal(1, deck.RemainingCount);
        Assert.Equal(bottom, deck.Draw());
        Assert.Equal(bottom, untouched.Draw());
    }

    [Fact]
    public void EmptyDeck()
    {
        var deck = new CardDeck(new SeededRandom(0));
        while (deck.RemainingCount > 0)
        {
            deck.Draw();
        }

        Assert.Throws<InvalidOperationException>(() => deck.Draw());
        Assert.Throws<InvalidOperationException>(() => deck.PeekBottom());
        Assert.Equal(0, deck.RemainingCount);
    }

    [Fact]
    public void InvalidRandom()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CardDeck(new InvalidIndexRandom(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CardDeck(new InvalidIndexRandom(52)));
    }

    [Fact]
    public void HandValues()
    {
        (CardRank[] Ranks, int Total, bool Soft, bool Natural)[] cases =
        {
            (new[] { CardRank.Ace, CardRank.Six }, 17, true, false),
            (new[] { CardRank.Ace, CardRank.Six, CardRank.King }, 17, false, false),
            (new[] { CardRank.Ace, CardRank.Ace, CardRank.Nine }, 21, true, false),
            (new[] { CardRank.Ace, CardRank.Ace, CardRank.Nine, CardRank.King }, 21, false, false),
            (new[] { CardRank.Ace, CardRank.Ace, CardRank.Ace, CardRank.Ace }, 14, true, false),
            (new[] { CardRank.Ace, CardRank.King }, 21, true, true),
            (new[] { CardRank.Seven, CardRank.Seven, CardRank.Seven }, 21, false, false),
            (new[] { CardRank.Ten, CardRank.King, CardRank.Two }, 22, false, false)
        };

        foreach (var test in cases)
        {
            Hand hand = MakeHand(test.Ranks);
            Assert.Equal(test.Total, hand.Total);
            Assert.Equal(test.Soft, hand.IsSoft);
            Assert.Equal(test.Natural, hand.IsBlackjack);
            Assert.Equal(test.Total > 21, hand.IsBust);
        }
    }

    [Fact]
    public void InvalidHandCards()
    {
        Hand hand = MakeHand(CardRank.Ace, CardRank.Ten);
        Assert.ThrowsAny<ArgumentException>(() => hand.Add(new Card(CardRank.Ace, CardSuit.Clubs)));
        Assert.Throws<ArgumentNullException>(() => hand.Add(null!));
        Assert.Equal(2, hand.Cards.Count);
        Assert.Equal(21, hand.Total);
    }

    [Fact]
    public void ReadOnlyHand()
    {
        var hand = new Hand();
        IReadOnlyList<Card> view = hand.Cards;
        hand.Add(new Card(CardRank.Two, CardSuit.Clubs));
        Assert.Single(view);
        Assert.Throws<NotSupportedException>(() => ((IList<Card>)view).Clear());
        Assert.Equal(2, hand.Total);
    }

    [Fact]
    public void DealerDecisions()
    {
        Assert.True(BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ten, CardRank.Six)));
        Assert.True(BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ace, CardRank.Five)));
        Assert.True(!BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ten, CardRank.Seven)));
        Assert.True(!BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ace, CardRank.Six)));
        Assert.True(!BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ace, CardRank.King)));
        Assert.True(!BlackjackRules.ShouldDealerHit(MakeHand(CardRank.King, CardRank.Queen, CardRank.Two)));
    }

    [Fact]
    public void Outcomes()
    {
        Hand natural = MakeHand(CardRank.Ace, CardRank.King);
        Hand twentyOne = MakeHand(CardRank.Seven, CardRank.Seven, CardRank.Seven);
        Hand eighteen = MakeHand(CardRank.Ten, CardRank.Eight);
        Hand seventeen = MakeHand(CardRank.Ten, CardRank.Seven);
        Hand bust = MakeHand(CardRank.King, CardRank.Queen, CardRank.Two);

        Assert.Equal(HandOutcome.Push, BlackjackRules.GetOutcome(natural, natural));
        Assert.Equal(HandOutcome.Blackjack, BlackjackRules.GetOutcome(natural, twentyOne));
        Assert.Equal(HandOutcome.Loss, BlackjackRules.GetOutcome(twentyOne, natural));
        Assert.Equal(HandOutcome.Blackjack, BlackjackRules.GetOutcome(natural, bust));
        Assert.Equal(HandOutcome.Win, BlackjackRules.GetOutcome(twentyOne, eighteen));
        Assert.Equal(HandOutcome.Push, BlackjackRules.GetOutcome(twentyOne, twentyOne));
        Assert.Equal(HandOutcome.Win, BlackjackRules.GetOutcome(eighteen, seventeen));
        Assert.Equal(HandOutcome.Loss, BlackjackRules.GetOutcome(seventeen, eighteen));
        Assert.Equal(HandOutcome.Win, BlackjackRules.GetOutcome(seventeen, bust));
        Assert.Equal(HandOutcome.Loss, BlackjackRules.GetOutcome(bust, seventeen));
        Assert.Equal(HandOutcome.Loss, BlackjackRules.GetOutcome(bust, bust));
    }

    [Fact]
    public void IncompleteHands()
    {
        var empty = new Hand();
        Assert.Equal(0, empty.Total);
        Assert.True(!empty.IsBlackjack && !empty.IsSoft && !empty.IsBust);
        Assert.Throws<InvalidOperationException>(() => BlackjackRules.ShouldDealerHit(empty));
        Assert.Throws<InvalidOperationException>(() => BlackjackRules.GetOutcome(empty, MakeHand(CardRank.Ace, CardRank.King)));
        Assert.Throws<InvalidOperationException>(() => BlackjackRules.GetOutcome(MakeHand(CardRank.Ten, CardRank.Seven), MakeHand(CardRank.Ten)));
    }

    [Fact]
    public void InvalidInputs()
    {
        Assert.Throws<ArgumentNullException>(() => new CardDeck(null!));
        Assert.Throws<ArgumentNullException>(() => BlackjackRules.ShouldDealerHit(null!));
        Assert.Throws<ArgumentNullException>(() => BlackjackRules.GetOutcome(null!, MakeHand(CardRank.Ace, CardRank.King)));
        Assert.Throws<ArgumentNullException>(() => BlackjackRules.GetOutcome(MakeHand(CardRank.Ace, CardRank.King), null!));
        var random = new SeededRandom(0);
        Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(-1));
        for (int index = 0; index < 100; index++)
        {
            int value = random.NextInt(2);
            Assert.True(value >= 0 && value < 2);
        }
    }

    private static Hand MakeHand(params CardRank[] ranks)
    {
        var hand = new Hand();
        var counts = new Dictionary<CardRank, int>();
        foreach (CardRank rank in ranks)
        {
            int count = counts.GetValueOrDefault(rank);
            hand.Add(new Card(rank, (CardSuit)count));
            counts[rank] = count + 1;
        }

        return hand;
    }
}
