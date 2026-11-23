namespace House.Clients;

public sealed record ShiftLuckBalance(ShiftBalanceSettings[] Shifts)
{
    public ShiftBalanceSettings ForShift(int shiftIndex)
    {
        if (Shifts is null || Shifts.Length == 0)
            throw new InvalidOperationException("Shift luck balance is empty.");
        if (shiftIndex < 0 || shiftIndex >= Shifts.Length)
            throw new ArgumentOutOfRangeException(nameof(shiftIndex));
        ShiftBalanceSettings settings = Shifts[shiftIndex]
            ?? throw new InvalidOperationException("Shift luck settings are missing.");
        settings.Validate();
        return settings;
    }
}
