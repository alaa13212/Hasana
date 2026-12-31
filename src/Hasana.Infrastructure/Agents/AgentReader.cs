using System.Globalization;
using Hasana.Application.Agents;
using Hasana.Application.Appreciations;
using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Appreciations;
using Hasana.Infrastructure.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentReader(HasanaDbContext db, IRichText richText, ITaskService tasks, ICommentPages comments, ISearchService search, IProjectService projects, IMyWorkService myWork, IAgentProjectTasks projectTasks, IStatusUpdateService statusUpdates, IStatusOwings owings, IBacklogHealthReader health, IMilestoneReader milestones, IGivenAppreciations appreciations, IPortfolioAccess portfolios, IConnectedGoalReader goals, IWorkingCalendarService calendars, IAgentSearchQueries queries, TimeProvider clock) : IAgentReader
{
    public async Task<AgentTask> GetTaskAsync(AgentTaskRequest request, CancellationToken cancellationToken)
    {
        long taskId = request.TaskId;
        CommentPosition? commentsBefore = AgentCommentCursor.Read(request.CommentsCursor);
        int subtaskOffset = AgentCursor.Read(request.SubtasksCursor);
        TaskDetail detail = await tasks.GetTaskAsync(taskId, cancellationToken);
        AgentSubtaskSlice subtasks = new(detail.SubtaskSections, subtaskOffset);
        string stored = await db.Tasks.AsNoTracking().Where(task => task.Id == taskId).Select(task => task.Description).SingleAsync(cancellationToken);
        ILookup<long, GivenAppreciation> given = await appreciations.ReadAsync([taskId, .. subtasks.Ids], cancellationToken);
        return new AgentTask(
            detail.Id,
            detail.Name,
            (await richText.NameAllForAgentAsync([stored], detail.CanEdit, cancellationToken))[0],
            detail.Status,
            detail.StatusName,
            detail.ParentId,
            detail.Assignee?.Name,
            detail.AssigneeTeam?.Name,
            detail.Requester?.Name,
            detail.DueDate,
            detail.StartDate,
            detail.RequestedDate,
            detail.CanEdit,
            detail.Dependencies.BlockingTasks.Select(AgentDependency.From).ToList(),
            detail.Dependencies.BlockedTasks.Select(AgentDependency.From).ToList(),
            detail.Homes.Select(home => new AgentHome(home.ProjectId, home.ProjectName, home.SectionId, home.SectionName)).ToList(),
            detail.Tags.Select(tag => new AgentNamed(tag.Id, tag.Name)).ToList(),
            detail.Fields.Select(AgentFieldValue.From).ToList(),
            AgentSubtasks.From(subtasks, given),
            (detail.Attachments ?? []).Select(AgentAttachment.From).ToList(),
            await ReadDeliverablesAsync(detail, cancellationToken),
            await ReadCommentsAsync(detail, commentsBefore, cancellationToken),
            AgentRelatedTasks.From(detail.RelatedTasks ?? RelatedTasksView.None),
            AgentRepeat.From(detail.Repeat),
            detail.IsMilestone,
            AgentLikes.From(detail.Likes),
            given[taskId].Select(AgentAppreciation.From).ToList(),
            await ReadDecisionRequestsAsync(detail, cancellationToken),
            AgentExpectedDeliverables.Of(detail));
    }

    public async Task<AgentProject> GetProjectAsync(long projectId, long? statusUpdateId, CancellationToken cancellationToken)
    {
        ProjectSettings settings = await projects.GetProjectSettingsAsync(projectId, cancellationToken);
        Project stored = await db.Projects.AsNoTracking().SingleAsync(project => project.Id == projectId, cancellationToken);
        AgentNamed? owner = await db.Projects.Where(project => project.Id == projectId && project.OwnerId != null)
            .Select(project => new AgentNamed(project.Owner!.Id, project.Owner.Name)).SingleOrDefaultAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ProjectStatusReadout status = (await owings.ReadStatusesAsync([projectId], calendar, cancellationToken))[projectId];
        StatusUpdateList updates = await statusUpdates.GetStatusUpdatesAsync(projectId, cancellationToken);
        return new AgentProject(settings.Id, settings.Name, settings.TeamName, settings.Visibility, (await richText.NameAllForAgentAsync([stored.Description], settings.CanEdit, cancellationToken))[0], settings.CanEdit, owner)
        {
            Sections = await db.ReadSectionNamesAsync(projectId, cancellationToken),
            IsCompleted = stored.IsCompleted,
            IsArchived = stored.IsArchived,
            ShiftMode = settings.ShiftMode,
            BacklogHealth = stored.Kind == ProjectKind.Backlog ? (await health.ReadAsync([projectId], cancellationToken))[projectId] : null,
            Dates = stored.Kind == ProjectKind.Delivery ? ProjectDates.From(stored, calendar.Today) : null,
            Milestones = stored.Kind == ProjectKind.Delivery ? await milestones.ReadAsync(projectId, cancellationToken) : null,
            StatusCadence = stored.Kind == ProjectKind.Delivery ? stored.StatusCadence : null,
            Status = status.Value,
            StatusGap = status.Gap,
            IsStatusLate = status.IsLate,
            LatestStatusUpdate = updates.Latest is null ? null : await ShowAsync(updates.Latest, cancellationToken),
            EarlierStatusUpdates = updates.Earlier,
            RequestedStatusUpdate = statusUpdateId is { } requested ? await ReadStatusUpdateAsync(projectId, requested, cancellationToken) : null,
            Portfolios = (await portfolios.ReadListingAsync(projectId, cancellationToken)).Select(portfolio => new AgentNamed(portfolio.Id, portfolio.Name)).ToList(),
            Goals = await goals.ReadAsync(new GoalItem(GoalItemKind.Project, projectId), cancellationToken),
        };
    }

    public async Task<AgentSearchResults> SearchAsync(AgentSearchRequest request, CancellationToken cancellationToken)
    {
        SearchQuery query = await queries.ReadAsync(request.Query, cancellationToken);
        SearchKind? kind = request.Kind ?? query.Kind;
        int offset = AgentCursor.Read(request.Cursor);
        if (kind is null && offset > 0)
            throw new RefusedException(Refusal.InvalidAgentPage);

        SearchForm form = query.OfKind(kind).ToForm();
        if (kind is not null)
            (form.Offset, form.Count) = (offset, AgentPage<AgentTaskRow>.SIZE);

        SearchResults found = await search.SearchAsync(form, cancellationToken);
        int? pagedFrom = kind is null ? null : offset;
        return new AgentSearchResults(
            PageOf(Show(found.Tasks, AgentTaskRow.From), pagedFrom),
            PageOf(Show(found.Projects, project => new AgentNamed(project.Id, project.Name)), pagedFrom),
            PageOf(Show(found.Teams, team => new AgentNamed(team.Id, team.Name)), pagedFrom),
            PageOf(Show(found.People, person => new AgentNamed(person.Id, person.Name)), pagedFrom),
            PageOf(Show(found.RecordedDecisions, AgentRecordedDecision.From), pagedFrom),
            PageOf(Show(found.Goals, AgentGoal.From), pagedFrom),
            PageOf(Show(found.Forms, AgentForm.From), pagedFrom));
    }

    public async Task<AgentPage<AgentTaskRow>> ListTasksAsync(AgentTaskListRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Query) && request.ProjectId is null)
            throw new RefusedException(Refusal.AgentListNeedsProjectOrQuery);

        int offset = AgentCursor.Read(request.Cursor);
        if (string.IsNullOrWhiteSpace(request.Query))
            return await projectTasks.ListAsync(new ProjectTaskPage(request.ProjectId!.Value, request.SectionId, offset), cancellationToken);

        SearchQuery query = await queries.ReadAsync(request.Query, cancellationToken);
        SearchScope? scope = query.Scope ?? (request.ProjectId is { } id ? new SearchScope(SearchScopeKind.Project, id) : null);
        FilterGroup? where = request.SectionId is { } sectionId ? (query.Where ?? new FilterGroup()).With([SectionCondition(sectionId)]) : query.Where;
        SearchForm form = query.WithFilter(where).In(scope).OfKind(SearchKind.Task).ToForm();
        (form.Offset, form.Count) = (offset, AgentPage<AgentTaskRow>.SIZE);
        SearchResults found = await search.SearchAsync(form, cancellationToken);
        return PageOf(new SearchGroup<AgentTaskRow>(await projectTasks.ShowAsync(found.Tasks.Items, cancellationToken), found.Tasks.Total), offset);
    }

    public async Task<AgentPage<AgentTaskRow>> ListMyTasksAsync(AgentMyTasksRequest request, CancellationToken cancellationToken)
    {
        SearchQuery query = await queries.ReadAsync(request.Query ?? string.Empty, cancellationToken);
        int offset = AgentCursor.Read(request.Cursor);
        MyTasks mine = await myWork.GetMyTasksAsync(new MyTasksQuery { Where = query.Where, Offset = offset, Count = AgentPage<AgentTaskRow>.SIZE + 1 }, cancellationToken);
        List<(TaskRow Task, AgentTaskPlaceReadout Place)> listed =
        [
            .. mine.Groups.SelectMany(group => RowsOf(group.YourMove, AgentTaskPlaceReadout.InPart(AgentMyTasksPart.YourMove, group.Name))),
            .. mine.Groups.SelectMany(group => RowsOf(group.WaitingOnOthers, AgentTaskPlaceReadout.InPart(AgentMyTasksPart.WaitingOnOthers, group.Name))),
            .. mine.Groups.SelectMany(group => RowsOf(group.CompletedThisWeek, AgentTaskPlaceReadout.InPart(AgentMyTasksPart.CompletedThisWeek, group.Name))),
        ];
        bool hasMore = listed.Count > AgentPage<AgentTaskRow>.SIZE;
        ILookup<long, GivenAppreciation> given = await appreciations.ReadAsync(listed.Select(row => row.Task.Id).ToArray(), cancellationToken);
        List<AgentTaskRow> rows = listed.Take(AgentPage<AgentTaskRow>.SIZE).Select(row => AgentTaskRow.From(row.Task, new AgentListedTaskReadout(row.Place, given[row.Task.Id]))).ToList();
        return new AgentPage<AgentTaskRow>(rows, hasMore ? (offset + AgentPage<AgentTaskRow>.SIZE).ToString(CultureInfo.InvariantCulture) : null);
    }

    private async Task<AgentStatusUpdate> ReadStatusUpdateAsync(long projectId, long statusUpdateId, CancellationToken cancellationToken)
    {
        StatusUpdateView view = await statusUpdates.GetStatusUpdateAsync(statusUpdateId, cancellationToken);
        return view.ProjectId == projectId ? await ShowAsync(view, cancellationToken) : throw new RefusedException(Refusal.UnknownStatusUpdate);
    }

    private async Task<AgentStatusUpdate> ShowAsync(StatusUpdateView view, CancellationToken cancellationToken)
    {
        StatusUpdate stored = await db.StatusUpdates.AsNoTracking().SingleAsync(update => update.Id == view.Summary.Id, cancellationToken);
        IReadOnlyList<string> texts = await richText.NameAllForAgentAsync([stored.CurrentProgress, stored.NextSteps], view.CanEdit, cancellationToken);
        return new AgentStatusUpdate(view.Summary, texts[0], texts[1], view.Progress, AgentLikes.From(view.Likes));
    }

    private static IEnumerable<(TaskRow Task, AgentTaskPlaceReadout Place)> RowsOf(IEnumerable<MyTaskRow> rows, AgentTaskPlaceReadout place) => rows.Select(row => (row.Task, place));

    private static SearchGroup<TOut> Show<TIn, TOut>(SearchGroup<TIn> group, Func<TIn, TOut> show) => new(group.Items.Select(show).ToList(), group.Total);

    /// <summary>The page <paramref name="group" /> is, from <paramref name="offset" /> leading on to the next; with no offset it only says how many there are.</summary>
    private static AgentPage<T> PageOf<T>(SearchGroup<T> group, int? offset) =>
        offset is { } from ? AgentPage<T>.At(group.Items, new AgentSlice(from, group.Total)) : new AgentPage<T>(group.Items, null, group.Total);

    private static FilterCondition SectionCondition(long sectionId) =>
        new() { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [sectionId.ToString(CultureInfo.InvariantCulture)] };

    /// <summary>The deliverables of <paramref name="task" />, each with the verdicts of all its rounds.</summary>
    private async Task<IReadOnlyList<AgentDeliverable>> ReadDeliverablesAsync(TaskDetail task, CancellationToken cancellationToken)
    {
        if (task.Review is not { } review)
            return [];

        IReadOnlyList<DeliverableView> deliverables = review.Deliverables;
        long[] ids = deliverables.Select(deliverable => deliverable.Id).ToArray();
        List<ReviewVerdict> stored = await db.ReviewVerdicts.AsNoTracking().Include(verdict => verdict.Round).Include(verdict => verdict.Reviewer)
            .Where(verdict => ids.Contains(verdict.Round.DeliverableId)).OrderBy(verdict => verdict.At).ThenBy(verdict => verdict.Id).ToListAsync(cancellationToken);
        IReadOnlyList<string> words = await richText.NameAllForAgentAsync(stored.Select(verdict => verdict.Comment).ToList(), task.CanEdit, cancellationToken);
        ILookup<long, AgentVerdict> verdicts = stored.Zip(words).ToLookup(verdict => verdict.First.Round.DeliverableId, verdict => AgentVerdict.From(verdict.First, verdict.Second));
        return deliverables.Select(deliverable => AgentDeliverable.From(deliverable, new AgentDeliverableReadout(review.HeadingOf(deliverable.Id), verdicts[deliverable.Id].ToList()))).ToList();
    }

    /// <summary>The Decision requests of <paramref name="task" />, each as its last round stands.</summary>
    private async Task<IReadOnlyList<AgentDecisionRequest>> ReadDecisionRequestsAsync(TaskDetail task, CancellationToken cancellationToken)
    {
        IReadOnlyList<DecisionRequestView> requests = task.DecisionRequests ?? [];
        long[] ids = requests.Select(request => request.Id).ToArray();
        Dictionary<long, DecisionRound> last = await db.DecisionRounds.AsNoTracking().Where(round => ids.Contains(round.RequestId))
            .GroupBy(round => round.RequestId).Select(rounds => rounds.OrderByDescending(round => round.Number).First()).ToDictionaryAsync(round => round.RequestId, cancellationToken);
        IReadOnlyList<string> texts = await richText.NameAllForAgentAsync([.. requests.Select(request => last[request.Id].Context), .. requests.Select(request => last[request.Id].Answer)], task.CanEdit, cancellationToken);
        return requests.Select((request, index) => AgentDecisionRequest.From(request, new AgentDecisionTexts(texts[index], texts[requests.Count + index]))).ToList();
    }

    private async Task<AgentPage<AgentComment>> ReadCommentsAsync(TaskDetail task, CommentPosition? before, CancellationToken cancellationToken)
    {
        CommentPage page = await comments.ReadNewestAsync(task.Id, new CommentSlice(before, AgentPage<AgentComment>.SIZE), cancellationToken);
        IReadOnlyList<CommentView> views = page.Comments;
        long[] ids = views.Select(view => view.Id).ToArray();
        Dictionary<long, string> bodies = await db.Comments.AsNoTracking().Where(comment => ids.Contains(comment.Id)).ToDictionaryAsync(comment => comment.Id, comment => comment.Body, cancellationToken);
        IReadOnlyList<string> named = await richText.NameAllForAgentAsync(views.Select(view => view.IsDeleted ? string.Empty : bodies[view.Id]).ToList(), task.CanEdit, cancellationToken);
        List<AgentComment> shown = views.Zip(named, (view, body) =>
            new AgentComment(view.Id, AgentComment.NameOf(view.Author), body, view.CreatedAt, view.IsDeleted, (view.Attachments ?? []).Select(AgentAttachment.From).ToList(), AgentLikes.From(view.Likes))).ToList();
        return new AgentPage<AgentComment>(shown, page.Next is { } next ? AgentCommentCursor.Write(next) : null, page.Total);
    }
}
