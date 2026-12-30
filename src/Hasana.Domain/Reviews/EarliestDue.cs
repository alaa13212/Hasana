namespace Hasana.Domain.Reviews;

/// <summary>The first day a verdict or decision can newly be asked for by, and the date already asked for, which may be past; null for none.</summary>
public readonly record struct EarliestDue(DateOnly Today, DateOnly? Standing = null)
{
    /// <summary>Whether <paramref name="date" /> is newly chosen and past.</summary>
    public bool IsBrokenBy(DateOnly? date) => date < Today && date != Standing;
}
