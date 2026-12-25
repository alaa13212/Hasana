using Hasana.Application.Forms;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class FormRequirement(HasanaDbContext db, IChangeActor actor, ITriageGate triage, ISharedReads reads) : IFormRequirement
{
    public async Task<bool> IsHeldToFormByAsync(long teamId, CancellationToken cancellationToken) => (await FindHoldingTeamsAsync(cancellationToken)).Contains(teamId);

    public async Task<IReadOnlySet<long>> FindRequiringTeamsAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken)
    {
        long[] requiring = await FindHoldingTeamsAsync(cancellationToken);
        if (requiring.Length == 0)
            return new HashSet<long>();

        IReadOnlyList<TaskItem> held = await FindHeldAsync(tasks, cancellationToken);
        return requiring.Where(teamId => held.Any(task => task.AssigneeTeamId != teamId)).ToHashSet();
    }

    public async Task<IReadOnlyList<OfferedForm>> FindRequiredFormsAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        if (placement.AssigneeId is not null && placement.TeamId == task.AssigningTeamId)
            return [];

        if (!(await FindRequiringTeamsAsync([task], cancellationToken)).Contains(placement.TeamId))
            return [];

        IReadOnlyList<OfferedForm> forms = await db.Forms.ListOfferedAsync(placement.TeamId, cancellationToken);
        return forms.Select(form => form.AsRequired()).ToList();
    }

    /// <summary>The ids of the teams that take tasks from the Actor only through a Form.</summary>
    private async Task<long[]> FindHoldingTeamsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<long> teamIds = await ReadRequiringTeamsAsync(cancellationToken);
        if (teamIds.Count == 0 || actor.PersonId is null)
            return [];

        IReadOnlyDictionary<long, TeamRights> rights = await actor.RightsInEachAsync(teamIds, cancellationToken);
        return teamIds.Where(teamId => AssignmentRule.NeedsForm(rights[teamId], actor.IsAgent)).ToArray();
    }

    /// <summary>The ids of the teams whose Form requirement has effect: they have an Offered form that takes answers.</summary>
    private Task<IReadOnlyList<long>> ReadRequiringTeamsAsync(CancellationToken cancellationToken) => reads.OnceAsync<IReadOnlyList<long>>(nameof(Team.IsFormRequired), async () =>
    {
        IQueryable<Form> offered = db.Forms.Where(Form.IS_OFFERED_AND_OPEN);
        return await db.Teams.Where(team => team.IsFormRequired && offered.Any(form => form.Project.TeamId == team.Id)).Select(team => team.Id).ToListAsync(cancellationToken);
    });

    /// <summary>Those of <paramref name="tasks" /> that the Actor assigns, rather than hands off or forwards, and that a Form can be filled in on.</summary>
    private async Task<IReadOnlyList<TaskItem>> FindHeldAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken)
    {
        List<TaskItem> fillable = tasks.Where(task => !task.IsMilestone).ToList();
        if (actor.IsAgent)
            return fillable;

        List<TaskItem> others = fillable.Where(task => !AssignmentRule.MayPassOn(task.AssigneeId, actor.PersonId)).ToList();
        List<TaskItem> waiting = others.Where(task => task.IsInIntake).ToList();
        if (waiting.Count == 0)
            return others;

        IReadOnlySet<long> triagedIds = (await triage.ReadRightsAsync(waiting, cancellationToken)).TriagedIds;
        return others.Where(task => !triagedIds.Contains(task.Id)).ToList();
    }
}
