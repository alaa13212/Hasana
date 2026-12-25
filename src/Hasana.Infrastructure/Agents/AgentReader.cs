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
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Appreciations;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentReader(HasanaDbContext db, IRichText richText, ITaskService tasks, ICommentService comments, ISearchService search, IProjectService projects, IMyWorkService myWork, IAgentProjectTasks projectTasks, IStatusUpdateService statusUpdates, IBacklogHealthReader health, IMilestoneReader milestones, IGivenAppreciations appreciations, IPortfolioAccess portfolios, IWorkingCalendarService calendars, TimeProvider clock) : IAgentReader
{
    public async Task<AgentTask> GetTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskDetail detail = await tasks.GetTaskAsync(taskId, cancellationToken);
        string stored = await db.Tasks.AsNoTracking().Where(task => task.Id == taskId).Select(task => task.Description).SingleAsync(cancellationToken);
        ILookup<long, GivenAppreciation> given = await appreciations.ReadAsync([taskId, .. detail.Subtasks.Select(subtask => subtask.Id)], cancellationToken);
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
            detail.StartDate,
            detail.RequestedDate,
            detail.CanEdit,
            detail.Dependencies.BlockingTasks.Select(AgentDependency.From).ToList(),
            detail.Dependencies.BlockedTasks.Select(AgentDependency.From).ToList(),
            detail.Homes.Select(home => new AgentHome(home.ProjectId, home.ProjectName, home.SectionId, home.SectionName)).ToList(),
            detail.Tags.Select(tag => new AgentNamed(tag.Id, tag.Name)).ToList(),
            detail.Fields.Select(AgentFieldValue.From).ToList(),
            detail.SubtaskSections.Select(section => new AgentSection(section.Id, section.Name, section.Tasks.Select(row => AgentTaskRow.From(row, new AgentListedTaskReadout(AgentTaskPlaceReadout.NONE, given[row.Id]))).ToList())).ToList(),
            (detail.Attachments ?? []).Select(AgentAttachment.From).ToList(),
            await ReadDeliverablesAsync(detail, cancellationToken),
            await ReadCommentsAsync(detail, cancellationToken),
            AgentRelatedTasks.From(detail.RelatedTasks ?? RelatedTasksView.None),
            AgentRepeat.From(detail.Repeat),
            detail.IsMilestone,
            AgentLikes.From(detail.Likes),
            given[taskId].Select(AgentAppreciation.From).ToList(),
            await ReadDecisionRequestsAsync(detail, cancellationToken));
    }

    public async Task<AgentProject> GetProjectAsync(long projectId, long? statusUpdateId, CancellationToken cancellationToken)
    {
        ProjectSettings settings = await projects.GetProjectSettingsAsync(projectId, cancellationToken);
        Project stored = await db.Projects.AsNoTracking().SingleAsync(project => project.Id == projectId, cancellationToken);
        AgentNamed? owner = await db.Projects.Where(project => project.Id == projectId && project.OwnerId != null)
            .Select(project => new AgentNamed(project.Owner!.Id, project.Owner.Name)).SingleOrDefaultAsync(cancellationToken);
        StatusUpdateList updates = await statusUpdates.GetStatusUpdatesAsync(projectId, cancellationToken);
        return new AgentProject(settings.Id, settings.Name, settings.TeamName, settings.Visibility, await richText.NameForAgentAsync(stored.Description, settings.CanEdit, cancellationToken), settings.CanEdit, owner)
        {
            IsCompleted = stored.IsCompleted,
            IsArchived = stored.IsArchived,
            ShiftMode = settings.ShiftMode,
            BacklogHealth = stored.Kind == ProjectKind.Backlog ? await health.ReadAsync(projectId, cancellationToken) : null,
            Dates = stored.Kind == ProjectKind.Delivery ? ProjectDates.From(stored, (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today) : null,
            Milestones = stored.Kind == ProjectKind.Delivery ? await milestones.ReadAsync(projectId, cancellationToken) : null,
            StatusCadence = stored.Kind == ProjectKind.Delivery ? stored.StatusCadence : null,
            IsStatusLate = updates.IsStatusLate,
            LatestStatusUpdate = updates.Latest is null ? null : await ShowAsync(updates.Latest, cancellationToken),
            EarlierStatusUpdates = updates.Earlier,
            RequestedStatusUpdate = statusUpdateId is { } requested ? await ReadStatusUpdateAsync(projectId, requested, cancellationToken) : null,
            Portfolios = (await portfolios.ReadListingAsync(projectId, cancellationToken)).Select(portfolio => new AgentNamed(portfolio.Id, portfolio.Name)).ToList(),
        };
    }

    public async Task<AgentSearchResults> SearchAsync(AgentSearchRequest request, CancellationToken cancellationToken)
    {
        SearchQuery query = AgentSearchQueries.Read(request.Query);
        SearchKind? kind = request.Kind ?? query.Kind;
        int offset = AgentCursor.Read(request.Cursor);
        if (kind is null && offset > 0)
            throw new RefusedException(Refusal.InvalidAgentPage);

        SearchForm form = (query with { Kind = kind }).ToForm();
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

        SearchQuery query = AgentSearchQueries.Read(request.Query);
        SearchScope? scope = query.Scope ?? (request.ProjectId is { } id ? new SearchScope(SearchScopeKind.Project, id) : null);
        FilterGroup? where = request.SectionId is { } sectionId ? (query.Where ?? new FilterGroup()).With([SectionCondition(sectionId)]) : query.Where;
        SearchForm form = (query with { Where = where, Scope = scope, Kind = SearchKind.Task }).ToForm();
        (form.Offset, form.Count) = (offset, AgentPage<AgentTaskRow>.SIZE);
        SearchResults found = await search.SearchAsync(form, cancellationToken);
        return PageOf(new SearchGroup<AgentTaskRow>(await projectTasks.ShowAsync(found.Tasks.Items, cancellationToken), found.Tasks.Total), offset);
    }

    public async Task<AgentPage<AgentTaskRow>> ListMyTasksAsync(AgentMyTasksRequest request, CancellationToken cancellationToken)
    {
        SearchQuery query = AgentSearchQueries.Read(request.Query ?? string.Empty);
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
        return new AgentStatusUpdate(view.Summary, await richText.NameForAgentAsync(stored.CurrentProgress, view.CanEdit, cancellationToken),
            await richText.NameForAgentAsync(stored.NextSteps, view.CanEdit, cancellationToken), view.Progress, AgentLikes.From(view.Likes));
    }

    private static IEnumerable<(TaskRow Task, AgentTaskPlaceReadout Place)> RowsOf(IEnumerable<MyTaskRow> rows, AgentTaskPlaceReadout place) => rows.Select(row => (row.Task, place));

    private static SearchGroup<TOut> Show<TIn, TOut>(SearchGroup<TIn> group, Func<TIn, TOut> show) => new(group.Items.Select(show).ToList(), group.Total);

    /// <summary>The page <paramref name="group" /> is, from <paramref name="offset" /> leading on to the next; with no offset it only says how many there are.</summary>
    private static AgentPage<T> PageOf<T>(SearchGroup<T> group, int? offset) =>
        offset is { } from ? AgentPage<T>.At(group.Items, new AgentSlice(from, group.Total)) : new AgentPage<T>(group.Items, null, group.Total);

    private static FilterCondition SectionCondition(long sectionId) =>
        new() { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [sectionId.ToString(CultureInfo.InvariantCulture)] };

    private static AgentDeliverable ToDeliverable(DeliverableView deliverable)
    {
        ReviewRoundView? round = deliverable.Rounds.MaxBy(candidate => candidate.Number);
        return new AgentDeliverable(deliverable.Id, deliverable.Name, deliverable.Outcome, round?.Number, deliverable.CanAttach, (round?.Attachments ?? []).Select(AgentAttachment.From).ToList(), deliverable.Kind is { } kind ? kind.Name.Length > 0 ? kind.Name : kind.Carries.ToString() : null, deliverable.Link.Length == 0 ? null : deliverable.Link);
    }

    /// <summary>The deliverables of <paramref name="task" />, each with the verdicts of all its rounds.</summary>
    private async Task<IReadOnlyList<AgentDeliverable>> ReadDeliverablesAsync(TaskDetail task, CancellationToken cancellationToken)
    {
        IReadOnlyList<DeliverableView> deliverables = task.Review?.Deliverables ?? [];
        long[] ids = deliverables.Select(deliverable => deliverable.Id).ToArray();
        List<ReviewVerdict> stored = await db.ReviewVerdicts.AsNoTracking().Include(verdict => verdict.Round).Include(verdict => verdict.Reviewer)
            .Where(verdict => ids.Contains(verdict.Round.DeliverableId)).OrderBy(verdict => verdict.At).ThenBy(verdict => verdict.Id).ToListAsync(cancellationToken);
        List<(long DeliverableId, AgentVerdict Verdict)> verdicts = [];
        foreach (ReviewVerdict verdict in stored)
        {
            string words = await richText.NameForAgentAsync(verdict.Comment, task.CanEdit, cancellationToken);
            verdicts.Add((verdict.Round.DeliverableId, new AgentVerdict(verdict.Reviewer.Name, verdict.Round.Number, verdict.Kind, words, verdict.At)));
        }

        return deliverables.Select(deliverable => ToDeliverable(deliverable) with { Verdicts = verdicts.Where(verdict => verdict.DeliverableId == deliverable.Id).Select(verdict => verdict.Verdict).ToList() }).ToList();
    }

    /// <summary>The Decision requests of <paramref name="task" />, each as its last round stands.</summary>
    private async Task<IReadOnlyList<AgentDecisionRequest>> ReadDecisionRequestsAsync(TaskDetail task, CancellationToken cancellationToken)
    {
        IReadOnlyList<DecisionRequestView> requests = task.DecisionRequests ?? [];
        long[] ids = requests.Select(request => request.Id).ToArray();
        List<DecisionRound> stored = await db.DecisionRounds.AsNoTracking().Where(round => ids.Contains(round.RequestId)).ToListAsync(cancellationToken);
        List<AgentDecisionRequest> read = [];
        foreach (DecisionRequestView request in requests)
        {
            DecisionRoundView round = request.Rounds.MaxBy(candidate => candidate.Number)!;
            DecisionRound texts = stored.Single(candidate => candidate.RequestId == request.Id && candidate.Number == round.Number);
            read.Add(new AgentDecisionRequest(request.Id, round.Number, round.Question, await richText.NameForAgentAsync(texts.Context, task.CanEdit, cancellationToken),
                round.Options.Select(option => option.Name).ToList(), round.Decider?.Name, round.Outcome, round.Options.FirstOrDefault(option => option.IsChosen)?.Name,
                await richText.NameForAgentAsync(texts.Answer, task.CanEdit, cancellationToken)));
        }

        return read;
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
            read.Add(new AgentComment(view.Id, AgentComment.NameOf(view.Author), body, view.CreatedAt, view.IsDeleted, (view.Attachments ?? []).Select(AgentAttachment.From).ToList(), AgentLikes.From(view.Likes)));
        }

        return read;
    }
}
