using House.Core;

namespace House.Clients;

public sealed record GuestSettings(int MinimumStake, int MaximumStake, int StandTotal);

public sealed class RegularClient
{
    private readonly GuestSettings _settings;

    public RegularClient(GuestSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.MinimumStake < 1 || settings.MaximumStake < settings.MinimumStake
            || settings.StandTotal is < 1 or > BlackjackRules.TargetTotal)
            throw new ArgumentOutOfRangeException(nameof(settings));
        _settings = settings;
    }

    public decimal ChooseStake(IRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        int length = _settings.MaximumStake - _settings.MinimumStake + 1;
        int offset = random.NextInt(length);
        if (offset < 0 || offset >= length)
            throw new ArgumentOutOfRangeException(nameof(random));
        return _settings.MinimumStake + offset;
    }

    public ClientAction Decide(SeatSnapshot hand, Card dealerUp)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(dealerUp);
        if (hand.Cards.Count < 2)
            throw new InvalidOperationException("The guest needs their initial cards.");
        return hand.Total < _settings.StandTotal ? ClientAction.Hit : ClientAction.Stand;
    }
}
