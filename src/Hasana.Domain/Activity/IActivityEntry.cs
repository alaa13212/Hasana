namespace Hasana.Domain.Activity;

/// <summary>One entry of an item's record of its own changes, whose time and id say where it stands in that record.</summary>
public interface IActivityEntry
{
    long Id { get; }

    /// <summary>When the entry's change was made.</summary>
    DateTimeOffset At { get; }
}
