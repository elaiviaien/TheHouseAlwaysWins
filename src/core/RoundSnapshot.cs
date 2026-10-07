namespace House.Core;

public enum RoundPhase { BetsOpen, BetsClosed, ClientTurns, DealerTurn, Settlements, Reaction }

public enum ClientAction { Hit, Stand }

public sealed record SeatSnapshot(int Seat, decimal Stake, IReadOnlyList<Card> Cards, int Total);

public sealed record RoundSnapshot(RoundPhase Phase, int? ActiveSeat, IReadOnlyList<SeatSnapshot> Seats,
    IReadOnlyList<Card> DealerCards, bool DealerCardHidden, int? DealerTotal);
