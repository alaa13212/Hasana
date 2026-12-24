namespace Hasana.Domain.Rules;

/// <summary>The days from <paramref name="First" /> to <paramref name="Last" />, both included; none when <paramref name="Last" /> comes first.</summary>
public readonly record struct DaySpan(DateOnly First, DateOnly Last)
{
    /// <summary>Whether <paramref name="day" /> is one of the days.</summary>
    public bool Contains(DateOnly day) => day >= First && day <= Last;
}
