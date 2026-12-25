using System.Globalization;
using Hasana.Application.Agents;
using Hasana.Application.Appreciations;
using Hasana.Application.Calendar;
using Hasana.Application.Likes;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Appreciations;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Likes;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentProjectTasks(HasanaDbContext db, IProjectAccess access, IProjectListHomes listHomes, IGivenLikes likes, IGivenAppreciations appreciations, IVisibility visibility, ITaskRows taskRows, IWorkingCalendarService calendar, TimeProvider clock) : IAgentProjectTasks
{
    public async Task<AgentPage<AgentTaskRow>> ListAsync(ProjectTaskPage page, CancellationToken cancellationToken)
    {
        (long projectId, long? sectionId, int offset) = page;
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        Dictionary<long, string> sections = await db.Sections.AsNoTracking()
            .Where(section => section.ProjectId == project.Id)
            .ToDictionaryAsync(section => section.Id, section => section.Name, cancellationToken);
        if (sectionId is { } chosen && !sections.ContainsKey(chosen))
            throw new RefusedException(Refusal.UnknownSection);

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskHome> homes = (await listHomes.ReadAsync(new ProjectListRequest(project, new ProjectQuery { ProjectId = project.Id }, scope), cancellationToken)).Homes;
        if (sectionId is { } only)
            homes = homes.Where(home => home.SectionId == only);

        IOrderedQueryable<TaskHome> ordered = homes
            .OrderBy(home => home.SectionId != null)
            .ThenBy(home => home.Section!.Position)
            .ThenBy(home => home.SectionId)
            .ThenBy(home => home.Position)
            .ThenBy(home => home.TaskId);
        TaskRowsSource<TaskHome> source = new(new TaskRowsReader(scope, (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today), ordered, home => home.Task, home => home.SectionId);
        List<GroupedTaskRow> read = await taskRows.ReadPageAsync(source, new TaskRowsWindow(offset, AgentPage<AgentTaskRow>.SIZE + 1), cancellationToken);
        ILookup<long, GivenAppreciation> given = await appreciations.ReadAsync(read.Select(row => row.Row.Id).ToArray(), cancellationToken);
        List<AgentTaskRow> rows = read
            .Take(AgentPage<AgentTaskRow>.SIZE)
            .Select(row => AgentTaskRow.From(row.Row, new AgentListedTaskReadout(AgentTaskPlaceReadout.OnPage(project.Name, row.GroupId is { } id ? sections[id] : null), given[row.Row.Id])))
            .ToList();
        return new AgentPage<AgentTaskRow>(rows, read.Count > rows.Count ? (offset + rows.Count).ToString(CultureInfo.InvariantCulture) : null);
    }

    public async Task<List<AgentTaskRow>> ShowAsync(IReadOnlyList<TaskResult> found, CancellationToken cancellationToken)
    {
        long[] ids = found.Select(task => task.Id).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<long, Facts> facts = await db.Tasks.AsNoTracking()
            .Where(task => ids.Contains(task.Id))
            .WherePart(task => task, scope.Tasks)
            .Select(task => new Facts(task.Id, task.Assignee == null ? null : task.Assignee.Name, task.DueDate, task.StartDate))
            .ToDictionaryAsync(fact => fact.TaskId, cancellationToken);
        List<Placement> placements = await db.TaskHomes.AsNoTracking()
            .Where(home => ids.Contains(home.TaskId) && home.SectionId != null)
            .Select(home => new Placement(home.TaskId, home.ProjectId, home.Section!.Name))
            .ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, LikesView> liked = await likes.ReadOfTasksAsync(ids, cancellationToken);
        ILookup<long, GivenAppreciation> given = await appreciations.ReadAsync(ids, cancellationToken);
        return found.Select(task =>
        {
            Facts? fact = facts.GetValueOrDefault(task.Id);
            string? section = placements.FirstOrDefault(place => place.TaskId == task.Id && place.ProjectId == task.ProjectId)?.SectionName;
            return AgentTaskRow.From(task, new AgentTaskReadout(fact?.AssigneeName, fact?.DueDate, fact?.StartDate, section) { Likes = liked[task.Id], Appreciations = given[task.Id] });
        }).ToList();
    }

    private sealed record Facts(long TaskId, string? AssigneeName, DateOnly? DueDate, DateOnly? StartDate);

    private sealed record Placement(long TaskId, long ProjectId, string SectionName);
}
