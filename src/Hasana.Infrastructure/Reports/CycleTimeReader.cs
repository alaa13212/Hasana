using Hasana.Domain.Calendar;
using Hasana.Domain.Reports;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reports;

internal sealed class CycleTimeReader(HasanaDbContext db) : ICycleTimeReader
{
    /// <summary>How many tasks' histories are held at once.</summary>
    private const int TASKS_PER_PAGE = 500;

    public async Task<CycleTimeReading> ReadAsync(CompletedWork work, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        List<CycleTime> times = new();
        List<CycleTime> parts = new();
        List<DateTimeOffset> leftOut = new();
        List<CompletedTask> completed = await work.Completed.OrderBy(task => task.Id).Select(CompletedTask.FROM_TASK).ToListAsync(cancellationToken);
        foreach (CompletedTask[] page in completed.Chunk(TASKS_PER_PAGE))
        {
            foreach (TaskCourse course in (await CoursesAsync(page, cancellationToken)).Where(course => course.IsOwnWork && work.Holds(course)))
            {
                if (course.Measure(calendar, work.TeamIds) is { } time)
                    times.Add(time);
                else
                    leftOut.Add(course.Task.CompletedAt);

                if (work.IsByTeam)
                    parts.AddRange(course.MeasureByTeam(calendar, work.TeamIds));
            }
        }

        return new CycleTimeReading(completed, times, leftOut) { Parts = parts };
    }

    private async Task<IEnumerable<TaskCourse>> CoursesAsync(IReadOnlyList<CompletedTask> tasks, CancellationToken cancellationToken)
    {
        long[] ids = tasks.Select(task => task.Id).ToArray();
        long[] idsWithParents = ids.Concat(tasks.Select(task => task.ParentId).OfType<long>()).Distinct().ToArray();
        ILookup<long, TaskStep> steps = (await db.TaskActivities.Where(entry => idsWithParents.Contains(entry.TaskId) && TaskStep.KINDS.Contains(entry.Kind))
            .OrderBy(entry => entry.Id).Select(TaskStep.FROM_ENTRY).ToListAsync(cancellationToken)).ToLookup(step => step.TaskId);
        ILookup<long, PausedTime> pauses = (await db.DueDatePauses.Where(pause => ids.Contains(pause.TaskId)).Select(PausedTime.FROM_PAUSE).ToListAsync(cancellationToken))
            .ToLookup(pause => pause.TaskId);
        return tasks.Select(task => new TaskCourse(task, steps[task.Id].ToList(), pauses[task.Id].ToList()) { ParentSteps = task.ParentId is { } parentId ? steps[parentId].ToList() : [] });
    }
}
