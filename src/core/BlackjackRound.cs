namespace House.Core;

public sealed class BlackjackRound
{
    private readonly CardDeck _deck;
    private readonly Hand[] _guests;
    private readonly Hand _dealer = new();
    private readonly decimal[] _stakes;
    private int _activeSeat;

    public BlackjackRound(IRandom random, int guestCount)
    {
        if (guestCount is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(guestCount));

        _deck = new CardDeck(random);
        _guests = Enumerable.Range(0, guestCount).Select(_ => new Hand()).ToArray();
        _stakes = new decimal[guestCount];
    }

    public RoundPhase Phase { get; private set; } = RoundPhase.BetsOpen;
    public int RemainingDeckCards => _deck.RemainingCount;

    public Card PeekTopCard()
    {
        RequireTrickPhase();
        return _deck.PeekTop();
    }

    public bool IsCardInDeck(Card card) => _deck.Contains(card);

    public Card PeekBottomCard()
    {
        RequireTrickPhase();
        return _deck.PeekBottom();
    }

    public void MoveBottomCardToTop()
    {
        RequireTrickPhase();
        _deck.MoveBottomToTop();
    }

    public RoundSnapshot Snapshot()
    {
        bool hideDealerCard = Phase == RoundPhase.ClientTurns;
        var seats = _guests.Select((hand, seat) =>
            new SeatSnapshot(seat, _stakes[seat], Array.AsReadOnly(hand.Cards.ToArray()), hand.Total)).ToArray();
        var dealerCards = hideDealerCard ? _dealer.Cards.Take(1) : _dealer.Cards;
        return new RoundSnapshot(Phase, hideDealerCard ? _activeSeat : null, Array.AsReadOnly(seats),
            Array.AsReadOnly(dealerCards.ToArray()), hideDealerCard,
            hideDealerCard || _dealer.Cards.Count == 0 ? null : _dealer.Total);
    }

    public void PlaceBet(int seat, decimal stake)
    {
        RequirePhase(RoundPhase.BetsOpen);
        if (seat < 0 || seat >= _guests.Length)
            throw new ArgumentOutOfRangeException(nameof(seat));

        Settlement.ValidateStake(stake);
        _stakes[seat] = stake;
    }

    public void CloseBets()
    {
        RequirePhase(RoundPhase.BetsOpen);
        if (_stakes.Any(stake => stake == 0))
            throw new InvalidOperationException("Each guest needs a stake before the deal.");
        Phase = RoundPhase.BetsClosed;
    }

    public void DealInitialCards()
    {
        RequirePhase(RoundPhase.BetsClosed);
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (Hand guest in _guests)
                guest.Add(_deck.Draw());
            _dealer.Add(_deck.Draw());
        }

        Phase = RoundPhase.ClientTurns;
        if (_dealer.IsBlackjack)
            Phase = RoundPhase.DealerTurn;
        else
            AdvancePastFinishedHands();
    }

    public void Act(int seat, ClientAction action)
    {
        RequirePhase(RoundPhase.ClientTurns);
        if (seat != _activeSeat)
            throw new InvalidOperationException("It is not this guest's turn.");

        switch (action)
        {
            case ClientAction.Hit:
                _guests[seat].Add(_deck.Draw());
                break;
            case ClientAction.Stand:
                _activeSeat++;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }
        AdvancePastFinishedHands();
    }

    public void ActWithBottomCard(int seat)
    {
        RequirePhase(RoundPhase.ClientTurns);
        if (seat != _activeSeat)
            throw new InvalidOperationException("It is not this guest's turn.");

        _guests[seat].Add(_deck.DrawBottom());
        AdvancePastFinishedHands();
    }

    public void StepDealer()
    {
        RequirePhase(RoundPhase.DealerTurn);
        if (_guests.Any(hand => !hand.IsBust && !hand.IsBlackjack) && BlackjackRules.ShouldDealerHit(_dealer))
        {
            _dealer.Add(_deck.Draw());
            return;
        }
        Phase = RoundPhase.Settlements;
    }

    public IReadOnlyList<Settlement> Settle()
    {
        RequirePhase(RoundPhase.Settlements);
        var payouts = _guests.Select((hand, seat) => Settlement.Calculate(seat, _stakes[seat], hand, _dealer)).ToArray();
        Phase = RoundPhase.Reaction;
        return Array.AsReadOnly(payouts);
    }

    private void AdvancePastFinishedHands()
    {
        while (_activeSeat < _guests.Length && _guests[_activeSeat].Total >= BlackjackRules.TargetTotal)
            _activeSeat++;
        if (_activeSeat == _guests.Length)
            Phase = RoundPhase.DealerTurn;
    }

    private void RequireTrickPhase()
    {
        if (Phase is RoundPhase.BetsOpen or RoundPhase.Settlements or RoundPhase.Reaction)
            throw new InvalidOperationException($"Card plan tricks are unavailable during {Phase}.");
    }

    private void RequirePhase(RoundPhase expected)
    {
        if (Phase != expected)
            throw new InvalidOperationException($"Expected {expected}, current phase is {Phase}.");
    }
}
