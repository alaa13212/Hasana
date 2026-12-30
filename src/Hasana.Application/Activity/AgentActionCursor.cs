namespace Hasana.Application.Activity;

/// <summary>Where an action stands in the list of what a person's agents did.</summary>
/// <param name="EntryId">The id of the action's entry among those of its <paramref name="Kind" />.</param>
public sealed record AgentActionCursor(DateTimeOffset At, AgentActionKind Kind, long EntryId)
{
    /// <summary>The place of <paramref name="action" />.</summary>
    public static AgentActionCursor Of(AgentActionView action) => new(action.At, action.Kind, action.EntryId);
}
