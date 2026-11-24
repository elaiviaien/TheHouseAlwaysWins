namespace House.Clients;

public sealed record GuestProfile(string Name, int MinimumStake, int MaximumStake, int StandTotal)
{
    public GuestSettings ToSettings() => new(MinimumStake, MaximumStake, StandTotal);
}
