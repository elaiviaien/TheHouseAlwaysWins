using System.Text.Json;

namespace House.Core;

public sealed record ShiftProgressionConfig(ShiftSettings[] Shifts)
{
    public ShiftSettings ForShift(int shiftIndex)
    {
        if (Shifts is null || Shifts.Length == 0)
            throw new InvalidOperationException("Shift progression is empty.");
        if (shiftIndex < 0 || shiftIndex >= Shifts.Length)
            throw new ArgumentOutOfRangeException(nameof(shiftIndex));
        return Shifts[shiftIndex];
    }
}

public sealed record ShiftCheckpoint(
    int ShiftIndex,
    int Seed,
    int CompletedRounds,
    decimal CasinoProfit,
    decimal DealerBalance,
    int DealerLuck,
    int ClientLuck,
    int BossAnger,
    int CrowdSuspicion,
    bool? StartsNewShift = null);

public static class ShiftCheckpointStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string Serialize(ShiftCheckpoint checkpoint)
    {
        Validate(checkpoint);
        return JsonSerializer.Serialize(checkpoint, Options);
    }

    public static ShiftCheckpoint Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Checkpoint JSON is empty.", nameof(json));
        ShiftCheckpoint checkpoint = JsonSerializer.Deserialize<ShiftCheckpoint>(json, Options)
            ?? throw new InvalidOperationException("Checkpoint could not be deserialized.");
        Validate(checkpoint);
        return checkpoint;
    }

    private static void Validate(ShiftCheckpoint data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.ShiftIndex < 0 || data.CompletedRounds < 0 || data.DealerBalance < 0
            || data.DealerLuck is < 0 or > 100 || data.ClientLuck is < 0 or > 100
            || data.BossAnger < 0 || data.CrowdSuspicion < 0)
            throw new ArgumentOutOfRangeException(nameof(data));
    }
}
