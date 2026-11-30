using System.Text.Json;
using System.Text.Json.Serialization;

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
    [property: JsonRequired] int ShiftIndex,
    [property: JsonRequired] int Seed,
    [property: JsonRequired] int CompletedRounds,
    [property: JsonRequired] decimal CasinoProfit,
    [property: JsonRequired] decimal DealerBalance,
    [property: JsonRequired] int DealerLuck,
    [property: JsonRequired] int ClientLuck,
    [property: JsonRequired] int BossAnger,
    [property: JsonRequired] int CrowdSuspicion,
    bool? StartsNewShift = null,
    int[]? GuestLuck = null,
    bool? LuckGameUsed = null,
    int CleanRoundStreak = 0,
    int TrickStreak = 0);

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
            || data.TrickStreak < 0 || data.TrickStreak > data.CompletedRounds
            || data.CleanRoundStreak < 0 || data.CleanRoundStreak > data.CompletedRounds
            || data.GuestLuck?.Any(value => value is < 0 or > 100) == true
            || data.BossAnger < 0 || data.CrowdSuspicion < 0)
            throw new ArgumentOutOfRangeException(nameof(data));
    }
}
