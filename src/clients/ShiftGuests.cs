namespace House.Clients;

public sealed record ShiftGuests(string Name, GuestProfile[] Guests, TableBetSettings TableBets)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || TableBets is null
            || Guests is null || Guests.Length is < 1 or > 3
            || Guests.Any(guest => guest is null || string.IsNullOrWhiteSpace(guest.Name))
            || Guests.Select(guest => guest.Name).Distinct().Count() != Guests.Length)
            throw new ArgumentException("A shift needs one to three uniquely named guests.");
        TableBets.Validate();
        foreach (GuestProfile guest in Guests)
            guest.ToSettings().Validate();
    }
}
