using System.Globalization;
using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.Calendar;
using Hasana.Domain.People;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reports;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

internal sealed class SearchService(HasanaDbContext db, IVisibility visibility, ITaskFiltering filtering, IProjectFiltering projectFiltering, ISearchSuggester suggester, ISearchNamer namer, ITaskRows taskRows, ITaskAccess access, IReportNumberReader reportNumbers, IStatusOwings owings, IWorkingCalendarService calendars, TimeProvider clock) : ISearchService
{
    /// <summary>How many of the tasks behind a number of a Report are looked up at once.</summary>
    private const int REPORTED_PER_BATCH = 500;

    /// <summary>How many tasks are shown at most when nothing is what a search asked for.</summary>
    private const int MAX_NEAREST = 10;

    public async Task<SearchResults> SearchAsync(SearchForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        ReportCondition.Enforce(form.Report);
        SearchResults found = await FindAsync(form, cancellationToken);
        return form.ShouldGuide && found.IsEmpty && form is { Report: null, Offset: 0, Kind: null or SearchKind.Task } ? await FindNearestAsync(form, cancellationToken) : found;
    }

    public async Task<IReadOnlyList<SearchSuggestion>> SuggestAsync(SearchSuggestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return await suggester.SuggestAsync(form, await visibility.GetScopeAsync(cancellationToken), cancellationToken);
    }

    public async Task<SearchNames> NameAsync(SearchNameForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        FilterRules.Enforce(form.Where);
        if (form.MoreFilters.Exists(filter => filter is null || !FilterRules.IsValid(filter)))
            throw new RefusedException(Refusal.InvalidFilter);

        ReportCondition.Enforce(form.Report);
        return await namer.NameAsync(form, await visibility.GetScopeAsync(cancellationToken), cancellationToken);
    }

    /// <summary>The tasks with every word a search for <paramref name="form" /> looks for outside the place it searches; when there are none, those with the most of its words or words like them.</summary>
    private async Task<SearchResults> FindNearestAsync(SearchForm form, CancellationToken cancellationToken)
    {
        SearchTyped typed = TypedConditions.For(form.Where?.Of ?? FilterOf.Tasks).Extract(form.Text, SearchOperators.EnglishNames);
        FilterGroup? where = typed.Within(form.Where);
        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(typed.Words);
        if (terms.Count == 0 || where?.Of == FilterOf.Projects)
            return SearchResults.Empty;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Expression<Func<TaskItem, bool>>? passes = await filtering.CompileAsync(new FilterRequest(where, scope), cancellationToken);
        SearchRequest request = new(scope, terms, SearchKind.Task, Math.Min(PageSize(form), MAX_NEAREST), passes) { ShouldExcerpt = true };
        if (form.Scope is not null && await FindTasksAsync(request, cancellationToken) is { Total: > 0 } elsewhere)
            return SearchResults.NearestOf(NearMatch.Elsewhere, elsewhere);

        return SearchResults.NearestOf(NearMatch.Similar, await ShowAsync(await new TaskSearch(db).ReadNearestAsync(request, cancellationToken), request, cancellationToken));
    }

    /// <summary>What has every word a search for <paramref name="form" /> looks for, the form being valid.</summary>
    private async Task<SearchResults> FindAsync(SearchForm form, CancellationToken cancellationToken)
    {
        SearchTyped typed = TypedConditions.For(form.Where?.Of ?? FilterOf.Tasks).Extract(form.Text, SearchOperators.EnglishNames);
        FilterGroup? where = typed.Within(form.Where);
        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(typed.Words);
        if (terms.Count == 0 && where is null && form.Scope is null && form.Report is null)
            return SearchResults.Empty;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (where?.Of == FilterOf.Projects)
        {
            Expression<Func<Project, bool>>? passing = await projectFiltering.CompileAsync(new FilterRequest(where, scope), cancellationToken);
            SearchRequest projects = new(scope, terms, SearchKind.Project, PageSize(form), null, Math.Max(form.Offset, 0));
            return SearchResults.Of(await FindProjectsAsync(projects, passing, cancellationToken));
        }

        if (where is not null || form.Scope is not null || form.Report is not null)
        {
            Expression<Func<TaskItem, bool>> passes = await filtering.CompileAsync(new FilterRequest(where, scope), cancellationToken) ?? (_ => true);
            if (form.Scope is { } place)
            {
                if (await ScopeFilterAsync(place, scope, cancellationToken) is not { } inPlace)
                    return SearchResults.Empty;

                passes = passes.And(await filtering.CompileAsync(new FilterRequest(inPlace, scope), cancellationToken) ?? (_ => true));
            }

            SearchRequest tasks = new(scope, terms, SearchKind.Task, PageSize(form), passes, Math.Max(form.Offset, 0));
            tasks = tasks with { ShouldExcerpt = form.ShouldGuide };
            return form.Report is { } report
                ? await FindReportedAsync(tasks, report, cancellationToken)
                : SearchResults.Of(await FindTasksAsync(tasks, cancellationToken));
        }

        SearchRequest request = form.Kind is null ? new(scope, terms, null, SearchForm.PREVIEW_COUNT) : new(scope, terms, form.Kind, PageSize(form), null, Math.Max(form.Offset, 0));
        request = request with { ShouldExcerpt = form.ShouldGuide };
        return new SearchResults(
            await FindTasksAsync(request, cancellationToken),
            await FindProjectsAsync(request, null, cancellationToken),
            await FindAsync(new SearchSource<Team, TeamSummary>(SearchKind.Team, db.Teams, TeamSummary.From), request, cancellationToken),
            await FindAsync(new SearchSource<Person, PersonSummary>(SearchKind.Person, db.People.Where(person => person.DeactivatedAt == null), PersonSummary.From), request, cancellationToken),
            await FindRecordedDecisionsAsync(request, cancellationToken),
            await FindGoalsAsync(request, cancellationToken),
            await FindFormsAsync(request, cancellationToken),
            Remainder: null,
            Near: null);
    }

    private static int PageSize(SearchForm form) => Math.Clamp(form.Count ?? SearchForm.MAX_COUNT, 1, SearchForm.MAX_COUNT);

    /// <summary>The filter that holds the tasks of <paramref name="place" />, a team's being those of the team and every team below it; null when the place does not exist or <paramref name="scope" /> may not read it.</summary>
    private async Task<FilterGroup?> ScopeFilterAsync(SearchScope place, ReadScope scope, CancellationToken cancellationToken)
    {
        FilterCondition condition = new() { Operator = FilterOperator.Is };
        if (place.Kind == SearchScopeKind.Project)
        {
            condition.Field = FilterField.Project;
            condition.Values = [place.Id.ToString(CultureInfo.InvariantCulture)];
            return await db.Projects.Where(scope.Projects).AnyAsync(project => project.Id == place.Id, cancellationToken) ? new FilterGroup { Conditions = [condition] } : null;
        }

        IReadOnlyList<long> teamIds = (await db.ReadTeamTreeAsync(cancellationToken)).SelfAndBelow(place.Id);
        condition.Field = place.Kind == SearchScopeKind.Intake ? FilterField.Intake : FilterField.AssigneeTeam;
        condition.Values = teamIds.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToList();
        return teamIds.Count == 0 ? null : new FilterGroup { Conditions = [condition] };
    }

    private async Task<SearchGroup<TaskResult>> FindTasksAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        if (!request.Includes(SearchKind.Task))
            return SearchGroup<TaskResult>.Empty;

        return await ShowAsync(await new TaskSearch(db).ReadAsync(request, cancellationToken), request, cancellationToken);
    }

    /// <summary>The tasks of <paramref name="found" />, less those gone since they were found.</summary>
    private async Task<SearchGroup<TaskResult>> ShowAsync(FoundTasks found, SearchRequest request, CancellationToken cancellationToken)
    {
        List<TaskResult> results = await ReadResultsAsync(new ShownTasks(found.ShownIds, null), request, cancellationToken);
        return new SearchGroup<TaskResult>(results, found.Total - (found.ShownIds.Length - results.Count));
    }

    /// <summary>The tasks behind the number <paramref name="report" /> names that <paramref name="request" /> finds, the longest first.</summary>
    private async Task<SearchResults> FindReportedAsync(SearchRequest request, ReportCondition report, CancellationToken cancellationToken)
    {
        ReportNumberReading reading = await reportNumbers.ReadAsync(report, cancellationToken);
        TaskSearch search = new(db);
        List<long> foundIds = new();
        int readable = 0;
        foreach (long[] ids in reading.Tasks.Keys.Chunk(REPORTED_PER_BATCH))
        {
            readable += await db.Tasks.Where(request.Scope.Tasks).CountAsync(task => ids.Contains(task.Id), cancellationToken);
            foundIds.AddRange(await search.Find(request).Where(task => ids.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken));
        }

        long[] shownIds = foundIds.OrderByDescending(id => reading.Tasks[id].Time).ThenBy(id => id).Skip(request.Skip).Take(request.Take).ToArray();
        List<TaskResult> results = await ReadResultsAsync(new ShownTasks(shownIds, reading.Tasks), request, cancellationToken);
        return SearchResults.OfReport(
            new SearchGroup<TaskResult>(results, foundIds.Count - (shownIds.Length - results.Count)),
            ReportRemainder.From(new ReportRemainderReadout(reading.Tasks.Count, readable, reading.OtherReviews)));
    }

    /// <summary>The tasks of <paramref name="tasks" />, in that order, less those gone since they were found.</summary>
    private async Task<List<TaskResult>> ReadResultsAsync(ShownTasks tasks, SearchRequest request, CancellationToken cancellationToken)
    {
        long[] shownIds = tasks.Ids;
        Dictionary<long, TaskItem> shown = await db.Tasks.AsNoTracking().Where(task => shownIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(request.Scope, shownIds, cancellationToken)).ToDictionary(page => page.Id, page => page.PageProjectId);
        long[] projectIds = pages.Values.OfType<long>().Distinct().ToArray();
        Dictionary<long, Project> projects = await db.Projects.AsNoTracking().Where(project => projectIds.Contains(project.Id)).ToDictionaryAsync(project => project.Id, cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        IQueryable<TaskItem> found = db.Tasks.AsNoTracking().Where(task => shownIds.Contains(task.Id));
        Dictionary<long, TaskRow> rows = (await taskRows.ReadRowsAsync(found, today, cancellationToken)).ToDictionary(row => row.Id);
        IReadOnlySet<long> changeable = await access.FindChangeableAsync(found, cancellationToken);
        IReadOnlyDictionary<long, SearchExcerpt> excerpts = request.ShouldExcerpt
            ? await new TaskTexts(db, request.Scope).FindExcerptsAsync(shown.Values, request.Terms, cancellationToken)
            : new Dictionary<long, SearchExcerpt>();
        return shownIds.Where(id => shown.ContainsKey(id) && pages.ContainsKey(id))
            .Select(id => TaskResult.From(shown[id], new TaskResultReadout(pages[id] is { } projectId ? projects.GetValueOrDefault(projectId) : null, rows.GetValueOrDefault(id), changeable.Contains(id), tasks.Reported?[id], excerpts.GetValueOrDefault(id)))).ToList();
    }

    /// <summary>The projects the searcher may read that have every word of the request and pass <paramref name="passing" />, null passing every one.</summary>
    private async Task<SearchGroup<ProjectSummary>> FindProjectsAsync(SearchRequest request, Expression<Func<Project, bool>>? passing, CancellationToken cancellationToken)
    {
        HashSet<long> pinned = await db.PinnedProjectIdsAsync(request.Scope, cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IQueryable<Project> readable = db.Projects.Include(project => project.Team).Where(request.Scope.Projects).Where(passing ?? (_ => true));
        SearchGroup<Project> found = await FindAsync(new SearchSource<Project, Project>(SearchKind.Project, readable, project => project), request, cancellationToken);
        IReadOnlyDictionary<long, ProjectStatusReadout> statuses = await owings.ReadStatusesAsync(found.Items.Select(project => project.Id).ToList(), calendar, cancellationToken);
        return new SearchGroup<ProjectSummary>(found.Items.Select(project => ProjectSummary.From(project, new ProjectListing(pinned.Contains(project.Id), calendar.Today, statuses.GetValueOrDefault(project.Id)))).ToList(), found.Total);
    }

    /// <summary>
    ///     The Recorded decisions of the projects the searcher may read that have every word of the request in what or why, those with the words in what first,
    ///     the standing before the superseded and those before the withdrawn among each, the newest first.
    /// </summary>
    private async Task<SearchGroup<RecordedDecisionResult>> FindRecordedDecisionsAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        if (!request.Includes(SearchKind.RecordedDecision))
            return SearchGroup<RecordedDecisionResult>.Empty;

        IQueryable<RecordedDecision> found = db.ReadableRecordedDecisions(request.Scope).MatchingAll(decision => decision.SearchText, request.Terms);
        int total = await found.CountAsync(cancellationToken);
        List<RecordedDecision> shown = await found.AsNoTracking()
            .OrderByDescending(SearchExtensions.MatchesAll<RecordedDecision>(decision => decision.WhatSearchText, request.Terms))
            .ThenBy(decision => decision.WithdrawnAt != null)
            .ThenBy(decision => decision.SupersededBy.Any(link => link.Decision.WithdrawnAt == null))
            .ThenByDescending(decision => decision.ListedAt).ThenByDescending(decision => decision.Id)
            .Skip(request.Skip).Take(request.Take)
            .ForSummary()
            .Include(decision => decision.Project)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        return new SearchGroup<RecordedDecisionResult>(shown.Select(RecordedDecisionResult.From).ToList(), total);
    }

    /// <summary>The goals the searcher may read that have every word of the request in the name or the description, those with the words in the name first and the open before the closed among each.</summary>
    private async Task<SearchGroup<GoalSummary>> FindGoalsAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        if (!request.Includes(SearchKind.Goal))
            return SearchGroup<GoalSummary>.Empty;

        IQueryable<Goal> found = db.Goals.AsNoTracking().Where(request.Scope.Goals).MatchingAll(goal => goal.SearchText, request.Terms);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        List<GoalSummary> shown = await found.OrderByDescending(SearchExtensions.MatchesAll<Goal>(goal => goal.NameSearchText, request.Terms))
            .ThenBy(goal => goal.ClosingUpdateId != null).ThenBy(goal => goal.Name).ThenBy(goal => goal.Id)
            .Skip(request.Skip).Take(request.Take)
            .Select(GoalSummary.ReadOn(today)).ToListAsync(cancellationToken);
        return new SearchGroup<GoalSummary>(shown, await found.CountAsync(cancellationToken));
    }

    private async Task<SearchGroup<FormResult>> FindFormsAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        if (!request.Includes(SearchKind.Form))
            return SearchGroup<FormResult>.Empty;

        IQueryable<Form> found = db.Forms.Where(Form.IsFoundBy(request.Scope)).NamedWith(request.Terms);
        List<FormResult> shown = await found.Skip(request.Skip).Take(request.Take).Select(FormResult.FROM_FORM).ToListAsync(cancellationToken);
        return new SearchGroup<FormResult>(shown, await found.CountAsync(cancellationToken));
    }

    private static async Task<SearchGroup<TResult>> FindAsync<TRow, TResult>(SearchSource<TRow, TResult> source, SearchRequest request, CancellationToken cancellationToken)
        where TRow : class, INamed, ISearchable
    {
        if (!request.Includes(source.Kind))
            return SearchGroup<TResult>.Empty;

        IQueryable<TRow> found = source.Rows.NamedWith(request.Terms);
        int total = await found.CountAsync(cancellationToken);
        List<TRow> shown = await found.AsNoTracking().Skip(request.Skip).Take(request.Take).ToListAsync(cancellationToken);
        return new SearchGroup<TResult>(shown.Select(source.Show).ToList(), total);
    }

    /// <summary>The ids of the tasks a search shows, in order, and what a number of a Report counted each for, null for a search from no Report.</summary>
    private readonly record struct ShownTasks(long[] Ids, IReadOnlyDictionary<long, ReportedTask>? Reported);
}
