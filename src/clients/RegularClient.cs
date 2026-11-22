using House.Core;

namespace House.Clients;

public sealed record GuestSettings(int MinimumStake, int MaximumStake, int StandTotal)
{
    public void Validate()
    {
        if (MinimumStake < 1 || MaximumStake < MinimumStake
            || StandTotal is < 1 or > BlackjackRules.TargetTotal)
            throw new ArgumentOutOfRangeException(nameof(GuestSettings));
    }

    public int PickStake(IRandom random)
    {
        Validate();
        return MinimumStake + CheckedRandom.Next(random, MaximumStake - MinimumStake + 1);
    }
}

public sealed class RegularClient
{
    private readonly GuestSettings _settings;

    public RegularClient(GuestSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        _settings = settings;
    }

    public decimal ChooseStake(IRandom random) => _settings.PickStake(random);

    public ClientAction Decide(SeatSnapshot hand, Card dealerUp)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(dealerUp);
        if (hand.Cards.Count < 2)
            throw new InvalidOperationException("The guest needs their initial cards.");
        return hand.Total < _settings.StandTotal ? ClientAction.Hit : ClientAction.Stand;
    }
}
