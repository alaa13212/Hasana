using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskDateRightsReader(ITaskAccess access, ITeamRights rights, ICurrentSession session) : ITaskDateRightsReader
{
    public async Task<IReadOnlyList<TaskDateRights>> ReadAsync(IQueryable<TaskItem> tasks, long projectId, CancellationToken cancellationToken)
    {
        List<TaskItem> dated = await tasks.AsNoTracking()
            .Include(task => task.Project).ThenInclude(project => project.Team)
            .Include(task => task.AssigneeTeam)
            .Where(task => task.DueDate != null && task.ClosedAt == null)
            .ToListAsync(cancellationToken);
        long callerId = session.RequirePersonId();
        Dictionary<long, TeamRights> byTeam = [];
        foreach (long teamId in dated.Select(task => task.AssigningTeamId).Distinct())
            byTeam[teamId] = await rights.GetAsync(callerId, teamId, cancellationToken);

        IReadOnlySet<long> changeable = await access.FindChangeableAsync(tasks.Where(task => task.IsMilestone && task.DueDate != null && task.ClosedAt == null), cancellationToken);
        return dated.Select(task => TaskDateRights.From(task, new TaskDateReadout(new TaskChanger(callerId, changeable.Contains(task.Id)), byTeam[task.AssigningTeamId], projectId))).ToList();
    }
}
