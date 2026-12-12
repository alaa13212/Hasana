using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Intake;

internal sealed class IntakeService(HasanaDbContext db, IVisibility visibility) : IIntakeService
{
    public async Task<IReadOnlyList<IntakeGroup>> GetIntakeAsync(long teamId, CancellationToken cancellationToken)
    {
        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        TeamTree tree = new(teams.Select(team => team.ToNode()));
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);

        List<Team> shown = InTreeOrder(teams, teams.Single(team => team.Id == teamId)).ToList();
        long[] teamIds = shown.Select(team => team.Id).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<TaskItem> waiting = await db.Tasks.AsNoTracking().Where(scope.Tasks)
            .Where(task => task.AssigneeId == null && task.ClosedAt == null && task.AssigneeTeamId != null && teamIds.Contains(task.AssigneeTeamId.Value))
            .Include(task => task.Requester).Include(task => task.SuggestedAssignee)
            .OrderBy(task => task.CreatedAt).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        ILookup<long, TaskItem> byTeam = waiting.ToLookup(task => task.AssigneeTeamId!.Value);
        return shown.Select(team => new IntakeGroup(team.Id, team.Name, byTeam[team.Id].Select(RowOf).ToList())).ToList();
    }

    private static IEnumerable<Team> InTreeOrder(List<Team> teams, Team top) =>
        teams.Where(team => team.ParentId == top.Id).SelectMany(child => InTreeOrder(teams, child)).Prepend(top);

    private static IntakeRow RowOf(TaskItem task) =>
        new(task.Id, task.Name, task.Status,
            task.Requester is null ? null : PersonSummary.From(task.Requester),
            task.SuggestedAssignee is null ? null : PersonSummary.From(task.SuggestedAssignee));
}
