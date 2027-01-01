using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class ReaderMoves(HasanaDbContext db, IOwedAnswers owedAnswers, ITeamRights teamRights, ICurrentSession session) : IReaderMoves
{
    public async Task<IReadOnlySet<long>> FindAsync(IEnumerable<TaskRow> rows, CancellationToken cancellationToken)
    {
        List<TaskRow> open = rows.Where(row => !row.Status.IsClosed()).ToList();
        if (open.Count == 0)
            return new HashSet<long>();

        long personId = session.RequirePersonId();
        IReadOnlySet<long> answered = await owedAnswers.FindOwedTaskIdsAsync(personId, open.Select(row => row.Id).ToArray(), cancellationToken);
        long[] intakeIds = open.Where(row => row.IsInIntake).Select(row => row.Id).ToArray();
        return intakeIds.Length == 0 ? answered : answered.Concat(await FindTriagedAsync(personId, intakeIds, cancellationToken)).ToHashSet();
    }

    /// <summary>Those of <paramref name="taskIds" /> that wait in an Intake the person with <paramref name="personId" /> triages, and not for their Requester to answer.</summary>
    private async Task<IEnumerable<long>> FindTriagedAsync(long personId, long[] taskIds, CancellationToken cancellationToken)
    {
        Dictionary<long, long> teamOf = await db.Tasks.Where(TaskItem.IS_IN_INTAKE.And(TaskWaits.HAS_QUESTION_FOR_REQUESTER.Not())).Where(task => taskIds.Contains(task.Id))
            .Select(task => new { task.Id, TeamId = task.AssigneeTeamId!.Value })
            .ToDictionaryAsync(task => task.Id, task => task.TeamId, cancellationToken);
        IReadOnlyDictionary<long, TeamRights> rights = await teamRights.GetEachAsync(personId, teamOf.Values.Distinct(), cancellationToken);
        return teamOf.Where(task => TriageRule.MayTriage(rights[task.Value])).Select(task => task.Key);
    }
}
