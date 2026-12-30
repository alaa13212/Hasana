using Hasana.Domain.Teams;

namespace Hasana.Application.Intake;

/// <summary>One team's part of an Intake page: the tasks waiting in its Intake, those to reassign, and for triagers each member's load against capacity.</summary>
public sealed record IntakeGroup(
    long TeamId,
    string TeamName,
    IReadOnlyList<IntakeRow> Tasks,
    IReadOnlyList<ReassignmentRow> ToReassign,
    IReadOnlyList<MemberLoad>? Members = null,
    int MemberCapacity = 0)
{
    /// <summary>Whether the reader triages there.</summary>
    public bool IsTriagedByReader { get; init; }

    /// <summary>How many tasks wait there that the reader may not read, whatever filter the others passed.</summary>
    public int HiddenCount { get; init; }

    /// <summary>The part of <paramref name="team" />.</summary>
    public static IntakeGroup From(Team team, IntakeGroupReadout readout) =>
        new(team.Id, team.Name, readout.Tasks, readout.ToReassign, readout.Members, readout.MemberCapacity) { IsTriagedByReader = readout.IsTriagedByReader, HiddenCount = readout.HiddenCount };

    /// <summary>This part without the waiting tasks with <paramref name="taskIds" />.</summary>
    public IntakeGroup Without(IReadOnlySet<long> taskIds) => this with { Tasks = Tasks.Where(task => !taskIds.Contains(task.Id)).ToList() };

    /// <summary>This part with <paramref name="change" /> made to each waiting task.</summary>
    public IntakeGroup Changing(Func<IntakeRow, IntakeRow> change) => this with { Tasks = Tasks.Select(change).ToList() };

    /// <summary>This part with <paramref name="task" /> waiting at <paramref name="place" />, counted from 0, or last when fewer wait.</summary>
    public IntakeGroup With(IntakeRow task, int place) => this with { Tasks = [.. Tasks.Take(place), task, .. Tasks.Skip(place)] };

    /// <summary>This part with <paramref name="added" /> more open tasks counted for the member with <paramref name="personId" />, fewer when below 0.</summary>
    public IntakeGroup WithOpenTasks(long? personId, int added) => this with
    {
        Members = Members?.Select(load => load.Member.Id == personId ? load with { OpenTasks = load.OpenTasks + added } : load).ToList(),
    };
}

/// <summary>What is read beside a team for its part of an Intake page; no members and no capacity for a reader who does not triage there.</summary>
public readonly record struct IntakeGroupReadout(IReadOnlyList<IntakeRow> Tasks, IReadOnlyList<ReassignmentRow> ToReassign, IReadOnlyList<MemberLoad> Members, int MemberCapacity)
{
    /// <summary>Whether the reader triages there.</summary>
    public bool IsTriagedByReader { get; init; }

    /// <summary>How many tasks wait there that the reader may not read.</summary>
    public int HiddenCount { get; init; }
}
