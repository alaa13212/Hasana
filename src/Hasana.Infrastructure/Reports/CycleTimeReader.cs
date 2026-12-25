using Hasana.Domain.Calendar;
using Hasana.Domain.Reports;
using Hasana.Domain.Tasks;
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
        for (long after = 0; ;)
        {
            List<CompletedTask> page = await PageAsync(work, after, cancellationToken);
            foreach (TaskCourse course in (await CoursesAsync(page, cancellationToken)).Where(course => course.IsOwnWork && work.Holds(course)))
            {
                if (course.Measure(calendar, work.TeamIds) is { } time)
                    times.Add(time);
                else
                    leftOut.Add(course.Task.CompletedAt);

                if (work.IsByTeam)
                    parts.AddRange(course.MeasureByTeam(calendar, work.TeamIds));
            }

            if (page.Count < TASKS_PER_PAGE)
                return new CycleTimeReading(times, leftOut) { Parts = parts };

            after = page[^1].Id;
        }
    }

    /// <summary>The next completed tasks of <paramref name="work" /> after the one with the id <paramref name="after" />, less Milestones and Rejected ones.</summary>
    private Task<List<CompletedTask>> PageAsync(CompletedWork work, long after, CancellationToken cancellationToken)
    {
        DateTimeOffset from = work.From;
        DateTimeOffset until = work.Until;
        return work.Tasks.Where(task => task.Id > after && task.ClosedAt >= from && task.ClosedAt < until && task.Status != WorkStatus.Rejected && !task.IsMilestone)
            .OrderBy(task => task.Id).Select(CompletedTask.FROM_TASK).Take(TASKS_PER_PAGE).ToListAsync(cancellationToken);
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
