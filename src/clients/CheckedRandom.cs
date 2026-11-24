using House.Core;

namespace House.Clients;

internal static class CheckedRandom
{
    public static int Next(IRandom random, int exclusiveMax)
    {
        ArgumentNullException.ThrowIfNull(random);
        int value = random.NextInt(exclusiveMax);
        if (value < 0 || value >= exclusiveMax)
            throw new ArgumentOutOfRangeException(nameof(random));
        return value;
    }
}
