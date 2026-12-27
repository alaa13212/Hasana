using Hasana.Application.Intake;

namespace Hasana.Server.Client.Triage;

/// <summary>Where an Intake item stood, by its team and its place in that Intake counted from 0.</summary>
public sealed record IntakePlace(long TeamId, int Index, IntakeRow Row)
{
    /// <summary>The id of the person the item went to; null for nobody.</summary>
    public long? AssigneeId { get; private init; }

    /// <summary>Where the item with <paramref name="taskId" /> stands in <paramref name="groups" />; null when it is in none.</summary>
    public static IntakePlace? Find(IReadOnlyList<IntakeGroup> groups, long taskId) =>
        groups.SelectMany(group => group.Tasks.Select((row, index) => new IntakePlace(group.TeamId, index, row))).FirstOrDefault(place => place.Row.Id == taskId);

    /// <summary>The place left for the person with <paramref name="personId" />; null for nobody.</summary>
    public IntakePlace LeftFor(long? personId) => this with { AssigneeId = personId };

    /// <summary>The Intakes without the item, counted among the open tasks of the person it went to; as they are when it is gone already.</summary>
    public IReadOnlyList<IntakeGroup> TakeFrom(IReadOnlyList<IntakeGroup> groups) =>
        Find(groups, Row.Id) is null ? groups : groups.Select(group => group.Without(new HashSet<long> { Row.Id }).WithOpenTasks(AssigneeId, 1)).ToList();

    /// <summary>The Intakes with the item back where it stood; as they are when it is there already.</summary>
    public IReadOnlyList<IntakeGroup> PutBackIn(IReadOnlyList<IntakeGroup> groups) =>
        Find(groups, Row.Id) is not null ? groups : groups.Select(group => (group.TeamId == TeamId ? group.With(Row, Index) : group).WithOpenTasks(AssigneeId, -1)).ToList();
}
