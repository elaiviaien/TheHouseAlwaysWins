namespace House.Clients;

public sealed record ShiftGuestRoster(GuestSettings[] ShiftProfiles)
{
    public GuestSettings ForShift(int shiftIndex)
    {
        if (ShiftProfiles is null || ShiftProfiles.Length == 0)
            throw new InvalidOperationException("Guest roster is empty.");
        int clamped = Math.Clamp(shiftIndex, 0, ShiftProfiles.Length - 1);
        return ShiftProfiles[clamped];
    }
}
