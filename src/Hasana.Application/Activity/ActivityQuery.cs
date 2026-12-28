namespace Hasana.Application.Activity;

/// <summary>Which page of an item's record of its own changes to read.</summary>
public class ActivityQuery
{
    /// <summary>How many entries a page holds at most.</summary>
    public const int PAGE_SIZE = 20;

    /// <summary>The id of the project, goal or task whose changes are read.</summary>
    public long ItemId { get; set; }

    /// <summary>The place of the earliest entry already read, whose earlier entries come next; null for the newest page.</summary>
    public ActivityPlace? Before { get; set; }
}
