using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>
///     One tracked entity change captured before a save so its live-update reach can be resolved once database-generated keys exist. <c>ChangedProperties</c> names
///     what the save changes on a row it modifies, and is empty for a row it adds or deletes.
/// </summary>
internal readonly record struct PendingChange(object Entity, EntityState State, IReadOnlyCollection<string> ChangedProperties, long? OriginalTeamId, long? OriginalPersonId)
{
    /// <summary>The people told, until the save, that the deliverable or Decision request is stalled; empty for any other row.</summary>
    public IReadOnlyList<long> FormerStallToldIds { get; private init; } = [];

    /// <summary>The change <paramref name="entry" /> is about to save.</summary>
    public static PendingChange Of(EntityEntry entry)
    {
        if (entry.State != EntityState.Modified)
            return new PendingChange(entry.Entity, entry.State, [], null, null);

        string[] changed = entry.Properties.Where(property => !Equals(property.OriginalValue, property.CurrentValue)).Select(property => property.Metadata.Name).ToArray();
        return new PendingChange(entry.Entity, entry.State, changed, OriginalIdOf(entry, TeamPropertyOf(entry.Entity)), OriginalIdOf(entry, PersonPropertyOf(entry.Entity)))
        {
            FormerStallToldIds = entry.Entity is IStallable ? (long[])entry.Property(nameof(IStallable.StallToldIds)).OriginalValue! : [],
        };
    }

    /// <summary>Whether the save changes one of <paramref name="propertyNames" /> on a row it modifies.</summary>
    public bool HasChanged(params IEnumerable<string> propertyNames) => propertyNames.Any(ChangedProperties.Contains);

    /// <summary>The property holding the team a deliverable or decision round asks to route, a task is assigned in, or a team sits under; null for any other row.</summary>
    private static string? TeamPropertyOf(object entity) => entity switch
    {
        Deliverable => nameof(Deliverable.TeamId),
        DecisionRound => nameof(DecisionRound.TeamId),
        TaskItem => nameof(TaskItem.AssigneeTeamId),
        Team => nameof(Team.ParentId),
        _ => null,
    };

    /// <summary>The property holding the decider of a decision round or the assignee of a task; null for any other row.</summary>
    private static string? PersonPropertyOf(object entity) => entity switch
    {
        DecisionRound => nameof(DecisionRound.DeciderId),
        TaskItem => nameof(TaskItem.AssigneeId),
        _ => null,
    };

    private static long? OriginalIdOf(EntityEntry entry, string? propertyName) => propertyName is null ? null : entry.Property(propertyName).OriginalValue as long?;
}
