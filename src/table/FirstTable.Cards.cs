using Godot;
using House.Core;

namespace House.Table;

public partial class FirstTable
{
    private static readonly Vector2 DeckPosition = new(128, 480);

    private void ClearCards()
    {
        _handActor.ResetMotion();
        foreach (CardView view in _cardViews.Values)
            view.QueueFree();
        _cardViews.Clear();
        if (_peekCardView is not null)
        {
            _peekCardView.Hide();
            _peekCardView.QueueFree();
            _peekCardView = null;
        }
    }

    private void SyncVisualCards(RoundSnapshot round)
    {
        var keep = new HashSet<string>();
        bool handMoved = false;

        for (int s = 0; s < round.Seats.Count; s++)
        {
            SeatSnapshot seat = round.Seats[s];
            Vector2 cardOrigin = _seatLayouts[s].Portrait + SeatOffset(s) + new Vector2(-96, 146);
            for (int c = 0; c < seat.Cards.Count; c++)
            {
                string key = $"g-{s}-{c}";
                keep.Add(key);
                PlaceCard(key, seat.Cards[c], cardOrigin + new Vector2(c * 37, 0), c * 0.05, ref handMoved);
            }
        }

        // Dealer cards centered at y = 466
        int dealerSlots = round.DealerCards.Count + (round.DealerCardHidden ? 1 : 0);
        float dealerBaseX = 640 - (dealerSlots * 46) / 2f - 20;
        for (int c = 0; c < round.DealerCards.Count; c++)
        {
            string key = $"d-{c}";
            keep.Add(key);
            PlaceCard(key, round.DealerCards[c], new Vector2(dealerBaseX + c * 46, 466), c * 0.06, ref handMoved);
        }
        if (round.DealerCardHidden)
        {
            string key = $"d-{round.DealerCards.Count}";
            keep.Add(key);
            PlaceCard(key, null, new Vector2(dealerBaseX + round.DealerCards.Count * 46, 466), 0.12, ref handMoved);
        }

        foreach (string stale in _cardViews.Keys.Where(k => !keep.Contains(k)).ToArray())
        {
            _cardViews[stale].QueueFree();
            _cardViews.Remove(stale);
        }

        if (_peekedBottom is { } peeked && _bjRound?.IsCardInDeck(peeked) != true)
            _peekedBottom = null;

        if (_peekedBottom is not null)
        {
            if (_peekCardView is null)
            {
                _peekCardView = new CardView(_peekedBottom) { Position = DeckPosition + new Vector2(61, 23), Scale = new Vector2(0.78f, 0.78f) };
                _cardsLayer.AddChild(_peekCardView);
            }
            else
            {
                _peekCardView.SetFace(_peekedBottom);
            }
        }
        else if (_peekCardView is not null)
        {
            _peekCardView.Hide();
            _peekCardView.QueueFree();
            _peekCardView = null;
        }
    }

    private void PlaceCard(string key, Card? face, Vector2 target, double delay, ref bool handMoved)
    {
        if (!_cardViews.TryGetValue(key, out CardView? view))
        {
            view = new CardView(face);
            _cardsLayer.AddChild(view);
            _cardViews[key] = view;
            view.Place(target, appear: true, paused: _paused, origin: DeckPosition, delay: handMoved ? delay : 0);
            if (!handMoved)
            {
                handMoved = true;
                _handActor.PlayDeal(DeckPosition, target);
                _handActor.SetPaused(_paused);
                SfxRequested?.Invoke("card");
            }
        }
        else
        {
            bool flipped = view.SetFace(face);
            view.Place(target, appear: flipped, paused: _paused, origin: view.Position, delay: 0, flip: flipped);
            if (flipped)
                SfxRequested?.Invoke("card");
        }
    }
}
