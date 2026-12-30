namespace Hasana.Domain.Tasks;

/// <summary>How a language writes a number of hours and of minutes, "{0}" standing for the number.</summary>
public readonly record struct DurationUnits(string Hours, string Minutes)
{
    /// <summary>As in "24h 30m".</summary>
    public static readonly DurationUnits ENGLISH = new("{0}h", "{0}m");
}
