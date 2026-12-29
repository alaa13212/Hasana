using Hasana.Application.Intake;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>One team's part of an Intake as an agent reads it: the tasks waiting, those to reassign, and each member's load with how many tasks a member is meant to have, both null for a reader who does not triage there.</summary>
public sealed record AgentIntakeTeam(long TeamId, string TeamName, IReadOnlyList<AgentIntakeItem> Tasks, IReadOnlyList<ReassignmentRow> ToReassign, IReadOnlyList<MemberLoad>? Members, int? MemberCapacity)
{
    /// <summary>The part <paramref name="group" /> shows, as it stands at <paramref name="now" />.</summary>
    public static AgentIntakeTeam From(IntakeGroup group, DateTimeOffset now)
    {
        bool isTriaged = group.Members is { Count: > 0 };
        return new AgentIntakeTeam(group.TeamId, group.TeamName, group.Tasks.Select(row => AgentIntakeItem.From(row, now)).ToList(), group.ToReassign, isTriaged ? group.Members : null, isTriaged ? group.MemberCapacity : null);
    }
}
