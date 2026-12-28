using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.DeviceCopies;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DeviceCopies;

internal sealed class DeviceCopyService(
    HasanaDbContext db,
    IVisibility visibility,
    ITeamRights rights,
    ITaskService tasks,
    ICommentService comments,
    ITaskActivityService activity,
    IRecordedDecisionService decisions,
    ISharedReads reads) : IDeviceCopyService
{
    /// <summary>How many tasks one query checks.</summary>
    private const int TASKS_PER_QUERY = 100;

    public async Task<CopiedItems> GetReadableAsync(CopiedItems copied, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(copied);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IReadOnlyDictionary<long, TeamRights> teams = copied.TriagedTeamIds.Count == 0 ? new Dictionary<long, TeamRights>() : await rights.GetEachAsync(scope.PersonId, copied.TriagedTeamIds, cancellationToken);
        List<long> taskIds = [];
        foreach (long[] page in copied.TaskIds.Chunk(TASKS_PER_QUERY))
            taskIds.AddRange(await db.Tasks.Where(scope.Tasks).Where(task => page.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken));

        return new CopiedItems
        {
            TaskIds = taskIds,
            ProjectIds = await db.Projects.Where(scope.Projects).Where(project => copied.ProjectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken),
            TriagedTeamIds = teams.Where(team => TriageRule.MayTriage(team.Value)).Select(team => team.Key).ToList(),
        };
    }

    public Task<IReadOnlyList<CopiedTask>> GetTasksAsync(CopiedTasksQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        return reads.ReadTogetherAsync<IReadOnlyList<CopiedTask>>(async () =>
        {
            List<CopiedTask> read = [];
            foreach (long taskId in query.TaskIds.Distinct())
            {
                if (await ReadTaskAsync(taskId, cancellationToken) is { } task)
                    read.Add(task);
            }

            return read;
        });
    }

    /// <summary>What a device stores of the task; null when the caller may not read it.</summary>
    private async Task<CopiedTask?> ReadTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        try
        {
            return new CopiedTask
            {
                Task = await tasks.GetTaskAsync(taskId, cancellationToken),
                Comments = await comments.GetCommentsAsync(taskId, cancellationToken),
                Activity = await activity.GetLatestActivityAsync(taskId, cancellationToken),
                RecordedDecisions = await decisions.GetForTaskAsync(taskId, cancellationToken),
            };
        }
        catch (RefusedException)
        {
            return null;
        }
    }
}
