using House.Core;

namespace House.Core.Checks;

internal static class Program
{
    private static int Main()
    {
        (string Name, Action Run)[] tests =
        {
            ("Card values and identity", CardValues),
            ("Invalid card data", InvalidCards),
            ("52 unique cards for 200 seeds", DeckContents),
            ("Same seed repeats the order", RepeatableShuffle),
            ("Injected random controls shuffle", InjectedRandom),
            ("Peek preserves order and last card", PeekDoesNotDraw),
            ("Empty deck rejects draw and peek", EmptyDeck),
            ("Invalid random is rejected", InvalidRandom),
            ("Aces, totals and natural blackjack", HandValues),
            ("Hand prevents duplicate and null cards", InvalidHandCards),
            ("Hand exposes a read-only view", ReadOnlyHand),
            ("Dealer stands on hard and soft 17", DealerDecisions),
            ("Natural, push, win, loss and bust", Outcomes),
            ("Incomplete hands are rejected", IncompleteHands),
            ("Null inputs and random bounds", InvalidInputs),
            ("Exact payouts and money conservation", SettlementChecks.Payouts),
            ("Round phases, hidden card and one settlement", RoundChecks.PhasesAndPrivacy),
            ("Shift progress and seeded replay", RoundChecks.ShiftProgress),
            ("Shift playlist rotates blackjack, roulette and dice", TableModesChecks.PlaylistCoversAllThreeTables),
            ("Roulette european wheel payouts and steering", TableModesChecks.RoulettePayoutsAndSteering),
            ("Dice roll, banking and loaded face", TableModesChecks.DiceRollAndBank),
            ("Card peek, bottom swap and reorder", CardTrickChecks.PeekSwapAndReorder),
            ("Dealer ledger reconciles salary, bonus, tips and expenses", LedgerChecks.ReconcilesSalaryBonusTipsAndExpenses),
            ("Multi-shift progression and checkpoint round-trip", ShiftCheckpointChecks.MultiShiftProgressionAndCheckpointRoundTrip),
            ("Roulette sector weights and dice bounce preparation", InfluenceSessionChecks.RouletteWeightsAndDiceBounce),
            ("Physical operation rewards, streak scaling and shift caps", OperationRewardChecks.CleanOperationTipsAndCaps),
            ("Three-shift session report and checkpoint progression", ShiftReportChecks.ThreeShiftSummaryAndCheckpoint),
            ("Each seated guest keeps their own luck", GuestLuckChecks.EachGuestKeepsOwnLuck)
        };

        int failed = 0;
        foreach ((string name, Action run) in tests)
        {
            try
            {
                run();
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception error)
            {
                failed++;
                Console.Error.WriteLine($"FAIL: {name}: {error.Message}");
            }
        }

        Console.WriteLine($"{tests.Length - failed}/{tests.Length} checks passed.");
        return failed == 0 ? 0 : 1;
    }

    private static void CardValues()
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
            Check.Equal(test.Value, new Card(test.Rank, CardSuit.Clubs).Value);
        }

        Check.Equal(new Card(CardRank.Ace, CardSuit.Clubs), new Card(CardRank.Ace, CardSuit.Clubs));
        Check.True(new Card(CardRank.Ace, CardSuit.Clubs) != new Card(CardRank.Ace, CardSuit.Spades));
    }

    private static void InvalidCards()
    {
        Check.Throws<ArgumentOutOfRangeException>(() => new Card((CardRank)0, CardSuit.Clubs));
        Check.Throws<ArgumentOutOfRangeException>(() => new Card((CardRank)14, CardSuit.Clubs));
        Check.Throws<ArgumentOutOfRangeException>(() => new Card(CardRank.Ace, (CardSuit)4));
    }

    private static void DeckContents()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            var deck = new CardDeck(new SeededRandom(seed));
            var drawn = new HashSet<Card>();
            for (int remaining = 52; remaining > 0; remaining--)
            {
                Check.Equal(remaining, deck.RemainingCount);
                Check.True(drawn.Add(deck.Draw()));
            }

            Check.Equal(0, deck.RemainingCount);
            foreach (CardSuit suit in Enum.GetValues<CardSuit>())
            {
                foreach (CardRank rank in Enum.GetValues<CardRank>())
                {
                    Check.True(drawn.Contains(new Card(rank, suit)));
                }
            }
        }
    }

    private static void RepeatableShuffle()
    {
        var first = new CardDeck(new SeededRandom(12345));
        var second = new CardDeck(new SeededRandom(12345));
        var different = new CardDeck(new SeededRandom(54321));
        bool hasDifference = false;
        while (first.RemainingCount > 0)
        {
            Card card = first.Draw();
            Check.Equal(card, second.Draw());
            hasDifference |= card != different.Draw();
        }

        Check.True(hasDifference);
    }

    private static void InjectedRandom()
    {
        var random = new KeepOrderRandom();
        var deck = new CardDeck(random);
        Check.Equal(new Card(CardRank.Ace, CardSuit.Clubs), deck.Draw());
        Check.Equal(new Card(CardRank.King, CardSuit.Spades), deck.PeekBottom());
        Check.True(random.Bounds.SequenceEqual(Enumerable.Range(2, 51).Reverse()));
    }

    private static void PeekDoesNotDraw()
    {
        var deck = new CardDeck(new SeededRandom(12345));
        var untouched = new CardDeck(new SeededRandom(12345));
        Card bottom = deck.PeekBottom();
        Check.Equal(bottom, deck.PeekBottom());
        Check.Equal(52, deck.RemainingCount);
        for (int index = 0; index < 51; index++)
        {
            Check.Equal(untouched.Draw(), deck.Draw());
            Check.Equal(bottom, deck.PeekBottom());
        }

        Check.Equal(1, deck.RemainingCount);
        Check.Equal(bottom, deck.Draw());
        Check.Equal(bottom, untouched.Draw());
    }

    private static void EmptyDeck()
    {
        var deck = new CardDeck(new SeededRandom(0));
        while (deck.RemainingCount > 0)
        {
            deck.Draw();
        }

        Check.Throws<InvalidOperationException>(() => deck.Draw());
        Check.Throws<InvalidOperationException>(() => deck.PeekBottom());
        Check.Equal(0, deck.RemainingCount);
    }

    private static void InvalidRandom()
    {
        Check.Throws<ArgumentOutOfRangeException>(() => new CardDeck(new InvalidIndexRandom(-1)));
        Check.Throws<ArgumentOutOfRangeException>(() => new CardDeck(new InvalidIndexRandom(52)));
    }

    private static void HandValues()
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
            Check.Equal(test.Total, hand.Total);
            Check.Equal(test.Soft, hand.IsSoft);
            Check.Equal(test.Natural, hand.IsBlackjack);
            Check.Equal(test.Total > 21, hand.IsBust);
        }
    }

    private static void InvalidHandCards()
    {
        Hand hand = MakeHand(CardRank.Ace, CardRank.Ten);
        Check.Throws<ArgumentException>(() => hand.Add(new Card(CardRank.Ace, CardSuit.Clubs)));
        Check.Throws<ArgumentNullException>(() => hand.Add(null!));
        Check.Equal(2, hand.Cards.Count);
        Check.Equal(21, hand.Total);
    }

    private static void ReadOnlyHand()
    {
        var hand = new Hand();
        IReadOnlyList<Card> view = hand.Cards;
        hand.Add(new Card(CardRank.Two, CardSuit.Clubs));
        Check.Equal(1, view.Count);
        Check.Throws<NotSupportedException>(() => ((IList<Card>)view).Clear());
        Check.Equal(2, hand.Total);
    }

    private static void DealerDecisions()
    {
        Check.True(BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ten, CardRank.Six)));
        Check.True(BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ace, CardRank.Five)));
        Check.True(!BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ten, CardRank.Seven)));
        Check.True(!BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ace, CardRank.Six)));
        Check.True(!BlackjackRules.ShouldDealerHit(MakeHand(CardRank.Ace, CardRank.King)));
        Check.True(!BlackjackRules.ShouldDealerHit(MakeHand(CardRank.King, CardRank.Queen, CardRank.Two)));
    }

    private static void Outcomes()
    {
        Hand natural = MakeHand(CardRank.Ace, CardRank.King);
        Hand twentyOne = MakeHand(CardRank.Seven, CardRank.Seven, CardRank.Seven);
        Hand eighteen = MakeHand(CardRank.Ten, CardRank.Eight);
        Hand seventeen = MakeHand(CardRank.Ten, CardRank.Seven);
        Hand bust = MakeHand(CardRank.King, CardRank.Queen, CardRank.Two);

        Check.Equal(HandOutcome.Push, BlackjackRules.GetOutcome(natural, natural));
        Check.Equal(HandOutcome.Blackjack, BlackjackRules.GetOutcome(natural, twentyOne));
        Check.Equal(HandOutcome.Loss, BlackjackRules.GetOutcome(twentyOne, natural));
        Check.Equal(HandOutcome.Blackjack, BlackjackRules.GetOutcome(natural, bust));
        Check.Equal(HandOutcome.Win, BlackjackRules.GetOutcome(twentyOne, eighteen));
        Check.Equal(HandOutcome.Push, BlackjackRules.GetOutcome(twentyOne, twentyOne));
        Check.Equal(HandOutcome.Win, BlackjackRules.GetOutcome(eighteen, seventeen));
        Check.Equal(HandOutcome.Loss, BlackjackRules.GetOutcome(seventeen, eighteen));
        Check.Equal(HandOutcome.Win, BlackjackRules.GetOutcome(seventeen, bust));
        Check.Equal(HandOutcome.Loss, BlackjackRules.GetOutcome(bust, seventeen));
        Check.Equal(HandOutcome.Loss, BlackjackRules.GetOutcome(bust, bust));
    }

    private static void IncompleteHands()
    {
        var empty = new Hand();
        Check.Equal(0, empty.Total);
        Check.True(!empty.IsBlackjack && !empty.IsSoft && !empty.IsBust);
        Check.Throws<InvalidOperationException>(() => BlackjackRules.ShouldDealerHit(empty));
        Check.Throws<InvalidOperationException>(() => BlackjackRules.GetOutcome(empty, MakeHand(CardRank.Ace, CardRank.King)));
        Check.Throws<InvalidOperationException>(() => BlackjackRules.GetOutcome(MakeHand(CardRank.Ten, CardRank.Seven), MakeHand(CardRank.Ten)));
    }

    private static void InvalidInputs()
    {
        Check.Throws<ArgumentNullException>(() => new CardDeck(null!));
        Check.Throws<ArgumentNullException>(() => BlackjackRules.ShouldDealerHit(null!));
        Check.Throws<ArgumentNullException>(() => BlackjackRules.GetOutcome(null!, MakeHand(CardRank.Ace, CardRank.King)));
        Check.Throws<ArgumentNullException>(() => BlackjackRules.GetOutcome(MakeHand(CardRank.Ace, CardRank.King), null!));
        var random = new SeededRandom(0);
        Check.Throws<ArgumentOutOfRangeException>(() => random.NextInt(0));
        Check.Throws<ArgumentOutOfRangeException>(() => random.NextInt(-1));
        for (int index = 0; index < 100; index++)
        {
            int value = random.NextInt(2);
            Check.True(value >= 0 && value < 2);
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
