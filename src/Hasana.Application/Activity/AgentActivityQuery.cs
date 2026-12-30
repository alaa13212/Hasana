namespace Hasana.Application.Activity;

/// <summary>Which agent actions to list.</summary>
public sealed record AgentActivityQuery
{
    /// <summary>How many actions a page holds at most.</summary>
    public const int PAGE_SIZE = 50;

    /// <summary>The person whose agents' actions are listed; the caller when null.</summary>
    public long? PersonId { get; set; }

    /// <summary>The time the actions listed start at; all of them when null.</summary>
    public DateTimeOffset? Since { get; set; }

    /// <summary>The place of the earliest action already read, whose earlier ones come next; null for the newest page.</summary>
    public AgentActionCursor? Before { get; set; }
}
