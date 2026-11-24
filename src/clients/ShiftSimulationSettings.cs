namespace House.Clients;

public sealed record ShiftSimulationSettings(int RoundsPerShift, int[] TrickSuccessPercents)
{
    public void Validate()
    {
        if (RoundsPerShift < 1 || TrickSuccessPercents is null || TrickSuccessPercents.Length == 0
            || TrickSuccessPercents.Any(percent => percent is < 0 or > 100))
            throw new ArgumentException("Invalid shift simulation settings.");
    }
}
