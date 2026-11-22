namespace House.Clients;

public sealed record ShiftGuestRoster(ShiftGuests[] Shifts)
{
    public ShiftGuests ForShift(int shiftIndex)
    {
        if (Shifts is null || Shifts.Length == 0)
            throw new InvalidOperationException("Guest roster is empty.");
        if (shiftIndex < 0 || shiftIndex >= Shifts.Length)
            throw new ArgumentOutOfRangeException(nameof(shiftIndex));
        ShiftGuests shift = Shifts[shiftIndex] ?? throw new InvalidOperationException("Shift guests are missing.");
        shift.Validate();
        return shift;
    }
}
