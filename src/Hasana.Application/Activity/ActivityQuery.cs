namespace Hasana.Application.Activity;

/// <summary>Which page of an item's record of its own changes to read.</summary>
public class ActivityQuery
{
    /// <summary>How many entries a page holds at most, unless it is to reach back to a time.</summary>
    public const int PAGE_SIZE = 20;

    /// <summary>How many entries a page that is to reach back to a time holds at most.</summary>
    public const int LONGEST_PAGE_SIZE = 200;

    /// <summary>The id of the project, goal or task whose changes are read.</summary>
    public long ItemId { get; set; }

    /// <summary>The place of the earliest entry already read, whose earlier entries come next; null for the newest page.</summary>
    public ActivityPlace? Before { get; set; }

    /// <summary>The time that the page is to reach back to, as far as <see cref="LONGEST_PAGE_SIZE" /> allows; null for a page of <see cref="PAGE_SIZE" />.</summary>
    public DateTimeOffset? BackTo { get; set; }
}
