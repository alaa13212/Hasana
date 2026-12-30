namespace Hasana.Domain.Tasks;

/// <summary>A date that moved from one value to another; null on either side means none.</summary>
public readonly record struct DateMove(DateOnly? From, DateOnly? To)
{
    /// <summary>Whether the date ended on a different value than it began.</summary>
    public bool IsMoved => From != To;

    /// <summary>The move back to where the date began.</summary>
    public DateMove Undo() => new(To, From);
}
