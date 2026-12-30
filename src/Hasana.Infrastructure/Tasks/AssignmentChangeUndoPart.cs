using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class AssignmentChangeUndoPart(
    HasanaDbContext db,
    ITaskAccess tasks,
    INoticeProducer notices,
    IMyTaskPlaces places,
    IChangeActor actor) : ITaskUndoPart
{
    private static readonly ActivityKind[] ASSIGNMENT_ACTIVITIES =
    [
        ActivityKind.Assigned,
        ActivityKind.AssignedToTeam,
        ActivityKind.Forwarded,
        ActivityKind.HandedOff,
        ActivityKind.ReturnedToIntake,
    ];

    public TaskUndoOrder UndoOrder => TaskUndoOrder.Assignment;

    public async Task<IReadOnlyList<UndoPartInfo>> FindAsync(Guid[] tokens, CancellationToken cancellationToken)
    {
        List<AssignmentChange> found = await db.AssignmentChanges.AsNoTracking().Where(item => tokens.Contains(item.Token)).ToListAsync(cancellationToken);
        return found.Select(UndoPartInfo.From).ToList();
    }

    public async Task UndoAsync(Guid token, CancellationToken cancellationToken)
    {
        AssignmentChange? change = await db.AssignmentChanges.SingleOrDefaultAsync(item => item.Token == token, cancellationToken);
        if (change is null)
            return;

        TaskItem task = await tasks.RequireReadAsync(change.TaskId, cancellationToken);
        await RequireMayAssignBeforeTeamAsync(task, change, cancellationToken);
        await RequireUnchangedSinceAsync(task, change, cancellationToken);

        QuestionAsker asker = task.QuestionAsker;
        task.UndoAssignmentChange(change);
        if (asker != change.QuestionAskerAfter)
            task.KeepQuestion(asker);

        if (change.DidDropStartDate && change.StartDateBefore is { } startBefore && task.CheckStartDate(startBefore, task.DueDate) != StartDateFault.None)
            throw new RefusedException(Refusal.UndoChangedSince);

        if (change.AddedFollowerIds.Length > 0)
            db.TaskFollowers.RemoveRange(await db.TaskFollowers.Where(follower => follower.TaskId == task.Id && change.AddedFollowerIds.Contains(follower.PersonId)).ToListAsync(cancellationToken));

        if (change.AddedHandOffId is { } handOffId)
            db.HandOffs.RemoveRange(await db.HandOffs.Where(handOff => handOff.Id == handOffId).ToListAsync(cancellationToken));

        if (change.ActivityIds.Length > 0)
            db.TaskActivities.RemoveRange(await db.TaskActivities.Where(entry => change.ActivityIds.Contains(entry.Id)).ToListAsync(cancellationToken));

        await places.GiveSectionsBackAsync(change, cancellationToken);
        db.AssignmentChanges.Remove(change);
    }

    public async Task SendHeldAsync(Guid[] tokens, CancellationToken cancellationToken)
    {
        List<AssignmentChange> held = await db.AssignmentChanges.Where(item => tokens.Contains(item.Token) && item.IsNoticeHeld).OrderBy(item => item.Id).ToListAsync(cancellationToken);
        foreach (AssignmentChange change in held)
            await notices.ProduceHeldAsync(change, cancellationToken);
    }

    public async Task ExpireAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await db.AssignmentChanges.SingleOrDefaultAsync(item => item.Token == token, cancellationToken) is not { } change)
            return;

        if (change.IsNoticeHeld)
            await notices.ProduceHeldAsync(change, cancellationToken);

        db.AssignmentChanges.Remove(change);
    }

    /// <summary>Refuses when the caller no longer has assignment rights in the team the task was in before the assignment.</summary>
    private async Task RequireMayAssignBeforeTeamAsync(TaskItem task, AssignmentChange change, CancellationToken cancellationToken)
    {
        long beforeTeamId = change.AssigneeTeamIdBefore ?? task.Project.TeamId;
        TeamRights assigner = await actor.RightsInAsync(beforeTeamId, cancellationToken);
        if (await db.Teams.Where(team => team.Id == beforeTeamId).Select(team => (bool?)team.IsLeadOnly).SingleOrDefaultAsync(cancellationToken) is not { } isLeadOnly)
            throw new RefusedException(Refusal.UndoChangedSince);

        if (!AssignmentRule.MayAssign(assigner, isLeadOnly))
            throw new RefusedException(Refusal.AssignmentNotAllowed);
    }

    /// <summary>Refuses when anything the assignment would put back has changed since it was made.</summary>
    private async Task RequireUnchangedSinceAsync(TaskItem task, AssignmentChange change, CancellationToken cancellationToken)
    {
        bool hasChangedState = task.AssigneeId != change.AssigneeIdAfter
                               || task.AssigneeTeamId != change.AssigneeTeamIdAfter
                               || task.SuggestedAssigneeId != change.SuggestedAssigneeIdAfter
                               || task.RequesterId != change.RequesterIdAfter
                               || task.IsClosed != change.IsClosed
                               || task.IsMilestone != change.IsMilestone
                               || change.DidDropStartDate && task.StartDate is not null;
        if (hasChangedState || task.QuestionAsker != change.QuestionAskerAfter && !await IsAskedBySetOffRuleAsync(task, change, cancellationToken))
            throw new RefusedException(Refusal.UndoChangedSince);

        if (change.ActivityIds.Length == 0)
            return;

        long last = change.ActivityIds.Max();
        bool didDropStart = change.DidDropStartDate;
        bool hasLaterEntry = await db.TaskActivities.AnyAsync(entry => entry.TaskId == task.Id && entry.Id > last
                                                                       && (ASSIGNMENT_ACTIVITIES.Contains(entry.Kind)
                                                                           || didDropStart && entry.Kind == ActivityKind.StartDateChanged), cancellationToken);
        if (hasLaterEntry)
            throw new RefusedException(Refusal.UndoChangedSince);
    }

    /// <summary>Whether the unanswered question on <paramref name="task" /> is that of a Rule which <paramref name="change" /> set off.</summary>
    private async Task<bool> IsAskedBySetOffRuleAsync(TaskItem task, AssignmentChange change, CancellationToken cancellationToken) =>
        task.QuestionAsker.TeamId is { } teamId && change.CauseId is { } causeId
        && await db.RuleRuns.AnyAsync(run => run.TaskId == task.Id && run.CauseId == causeId && run.Rule.TeamId == teamId
                                             && run.Actions.Any(action => action.Kind == RuleActionKind.AskRequester && action.SkippedFor == null), cancellationToken);
}
