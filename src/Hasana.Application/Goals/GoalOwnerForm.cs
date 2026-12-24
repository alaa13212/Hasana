namespace Hasana.Application.Goals;

/// <summary>What naming a Goal owner asks.</summary>
public sealed class GoalOwnerForm
{
    public long GoalId { get; set; }

    /// <summary>The id of the person; null for no owner.</summary>
    public long? PersonId { get; set; }
}
