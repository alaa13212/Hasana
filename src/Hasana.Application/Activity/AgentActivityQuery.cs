namespace Hasana.Application.Activity;

/// <summary>Which agent actions to list.</summary>
public sealed record AgentActivityQuery
{
    /// <summary>The person whose agents' actions are listed; the caller when null.</summary>
    public long? PersonId { get; set; }

    /// <summary>The time the actions listed start at; all of them when null.</summary>
    public DateTimeOffset? Since { get; set; }
}
