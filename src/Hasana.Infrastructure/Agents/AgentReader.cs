using System.Globalization;
using Hasana.Application.Agents;
using Hasana.Application.Comments;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentReader(HasanaDbContext db, IRichText richText, ITaskService tasks, ICommentService comments, ISearchService search, IProjectService projects, IMyWorkService myWork) : IAgentReader
{
    public async Task<AgentTask> GetTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskDetail detail = await tasks.GetTaskAsync(taskId, cancellationToken);
        string stored = await db.Tasks.AsNoTracking().Where(task => task.Id == taskId).Select(task => task.Description).SingleAsync(cancellationToken);
        return new AgentTask(
            detail.Id,
            detail.Name,
            await richText.NameForAgentAsync(stored, detail.CanEdit, cancellationToken),
            detail.Status,
            detail.StatusName,
            detail.ParentId,
            detail.Assignee?.Name,
            detail.AssigneeTeam?.Name,
            detail.Requester?.Name,
            detail.DueDate,
            detail.RequestedDate,
            detail.CanEdit,
            detail.Homes.Select(home => new AgentHome(home.ProjectId, home.ProjectName, home.SectionId, home.SectionName)).ToList(),
            detail.Tags.Select(tag => new AgentNamed(tag.Id, tag.Name)).ToList(),
            detail.Fields.Select(AgentFieldValue.From).ToList(),
            detail.SubtaskSections.Select(section => new AgentSection(section.Id, section.Name, section.Tasks.Select(row => AgentTaskRow.From(row, null)).ToList())).ToList(),
            (detail.Attachments ?? []).Select(AgentAttachment.From).ToList(),
            (detail.Review?.Deliverables ?? []).Select(ToDeliverable).ToList(),
            await ReadCommentsAsync(detail, cancellationToken));
    }

    public async Task<AgentSearchResults> SearchAsync(AgentSearchRequest request, CancellationToken cancellationToken)
    {
        SearchQuery query = AgentSearchQueries.Read(request.Query);
        SearchResults found = await search.SearchAsync((query with { Kind = request.Kind ?? query.Kind }).ToForm(), cancellationToken);
        return new AgentSearchResults(
            AgentPage<AgentTaskRow>.Of(found.Tasks.Items.Select(AgentTaskRow.From).ToList(), request.Cursor),
            Named(found.Projects.Items.Select(project => new AgentNamed(project.Id, project.Name)), request.Cursor),
            Named(found.Teams.Items.Select(team => new AgentNamed(team.Id, team.Name)), request.Cursor),
            Named(found.People.Items.Select(person => new AgentNamed(person.Id, person.Name)), request.Cursor));
    }

    public async Task<AgentPage<AgentTaskRow>> ListTasksAsync(AgentTaskListRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Query) && request.ProjectId is { } projectId)
            return await ListProjectAsync(new ProjectListing(projectId, request.SectionId), request.Cursor, cancellationToken);

        if (string.IsNullOrWhiteSpace(request.Query) && request.ProjectId is null)
            throw new RefusedException(Refusal.AgentListNeedsProjectOrQuery);

        SearchQuery query = AgentSearchQueries.Read(request.Query ?? string.Empty);
        SearchScope? scope = query.Scope ?? (request.ProjectId is { } id ? new SearchScope(SearchScopeKind.Project, id) : null);
        FilterGroup? where = request.SectionId is { } sectionId ? (query.Where ?? new FilterGroup()).With([SectionCondition(sectionId)]) : query.Where;
        SearchResults found = await search.SearchAsync((query with { Where = where, Scope = scope, Kind = SearchKind.Task }).ToForm(), cancellationToken);
        return AgentPage<AgentTaskRow>.Of(found.Tasks.Items.Select(AgentTaskRow.From).ToList(), request.Cursor);
    }

    public async Task<AgentPage<AgentTaskRow>> ListMyTasksAsync(AgentMyTasksRequest request, CancellationToken cancellationToken)
    {
        SearchQuery query = AgentSearchQueries.Read(request.Query ?? string.Empty);
        MyTasks mine = await myWork.GetMyTasksAsync(new MyTasksQuery { Where = query.Where }, cancellationToken);
        List<AgentTaskRow> rows =
        [
            .. mine.YourMove.Select(row => AgentTaskRow.From(row, nameof(MyTasks.YourMove))),
            .. mine.WaitingOnOthers.Select(row => AgentTaskRow.From(row, nameof(MyTasks.WaitingOnOthers))),
            .. mine.CompletedThisWeek.Select(row => AgentTaskRow.From(row, nameof(MyTasks.CompletedThisWeek))),
        ];
        return AgentPage<AgentTaskRow>.Of(rows, request.Cursor);
    }

    private static FilterCondition SectionCondition(long sectionId) =>
        new() { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [sectionId.ToString(CultureInfo.InvariantCulture)] };

    private static AgentPage<AgentNamed> Named(IEnumerable<AgentNamed> items, string? cursor) => AgentPage<AgentNamed>.Of(items.ToList(), cursor);

    private static AgentDeliverable ToDeliverable(DeliverableView deliverable)
    {
        ReviewRoundView? round = deliverable.Rounds.MaxBy(candidate => candidate.Number);
        return new AgentDeliverable(deliverable.Id, deliverable.Name, deliverable.Outcome, round?.Number, deliverable.CanAttach, (round?.Attachments ?? []).Select(AgentAttachment.From).ToList());
    }

    private async Task<AgentPage<AgentTaskRow>> ListProjectAsync(ProjectListing listing, string? cursor, CancellationToken cancellationToken)
    {
        ProjectDetail project = await projects.GetProjectAsync(new ProjectQuery { ProjectId = listing.ProjectId }, cancellationToken);
        List<AgentTaskRow> rows = project.Sections
            .Where(section => listing.SectionId is null || section.Id == listing.SectionId)
            .SelectMany(section => section.Tasks.Select(task => AgentTaskRow.From(task, project.Name) with { Group = section.Name }))
            .ToList();
        return AgentPage<AgentTaskRow>.Of(rows, cursor);
    }

    private async Task<IReadOnlyList<AgentComment>> ReadCommentsAsync(TaskDetail task, CancellationToken cancellationToken)
    {
        IReadOnlyList<CommentView> views = await comments.GetCommentsAsync(task.Id, cancellationToken);
        long[] ids = views.Select(view => view.Id).ToArray();
        Dictionary<long, string> bodies = await db.Comments.AsNoTracking().Where(comment => ids.Contains(comment.Id)).ToDictionaryAsync(comment => comment.Id, comment => comment.Body, cancellationToken);
        List<AgentComment> read = new();
        foreach (CommentView view in views)
        {
            string body = view.IsDeleted ? string.Empty : await richText.NameForAgentAsync(bodies[view.Id], task.CanEdit, cancellationToken);
            read.Add(new AgentComment(view.Id, view.Author.Name, body, view.CreatedAt, view.IsDeleted, (view.Attachments ?? []).Select(AgentAttachment.From).ToList()));
        }

        return read;
    }

    private readonly record struct ProjectListing(long ProjectId, long? SectionId);
}
