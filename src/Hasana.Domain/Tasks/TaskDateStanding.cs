using Hasana.Domain.Teams;

namespace Hasana.Domain.Tasks;

/// <summary>What of a task decides who may change its dates.</summary>
/// <param name="AssigneeId">The id of the person the task is assigned to; null while it has no assignee.</param>
public readonly record struct TaskDateStanding(long? AssigneeId, bool IsClosed, bool IsMilestone, bool IsInIntake, bool HasDueDate)
{
    /// <summary>Whether the task may carry a Start date: it has a committed Due date, is not waiting in Intake and is no Milestone.</summary>
    public bool CanHaveStartDate => HasDueDate && !IsInIntake && !IsMilestone;

    /// <summary>
    ///     Whether <paramref name="changer" /> with <paramref name="teamRights" /> in the task's team may change its dates while it is open: a Milestone's plain
    ///     date anyone who may change it, else its assignee, a lead or Dispatcher, or a Rule of a project of that team. A Rule changes no Milestone of another team.
    /// </summary>
    public bool MayChange(TaskChanger changer, TeamRights teamRights) =>
        !IsClosed && (!changer.IsRule || teamRights.Role is not null)
                  && (IsMilestone ? changer.CanChangeTask : changer.IsRule || changer.Is(AssigneeId) || teamRights.Has(TeamRight.Dispatch));

    /// <summary>Whether <paramref name="changer" /> with <paramref name="teamRights" /> in the task's team may give it a Start date or change the one it has.</summary>
    public bool MayChangeStartDate(TaskChanger changer, TeamRights teamRights) => CanHaveStartDate && MayChange(changer, teamRights);
}
