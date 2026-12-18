using System.Linq.Expressions;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

internal sealed class SearchService(HasanaDbContext db, IVisibility visibility, ITaskFiltering filtering) : ISearchService
{
    public async Task<SearchResults> SearchAsync(SearchForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(form.Text);
        if (terms.Count == 0 && form.Where is null)
            return SearchResults.Empty;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (form.Where is not null)
        {
            Expression<Func<TaskItem, bool>> passes = await filtering.CompileAsync(new FilterRequest(form.Where, scope), cancellationToken) ?? (_ => true);
            return SearchResults.Empty with { Tasks = await FindTasksAsync(new SearchRequest(scope, terms, SearchKind.Task, SearchForm.MAX_COUNT, passes), cancellationToken) };
        }

        SearchRequest request = new(scope, terms, form.Kind, form.Kind is null ? SearchForm.PREVIEW_COUNT : SearchForm.MAX_COUNT);
        return new SearchResults(
            await FindTasksAsync(request, cancellationToken),
            await FindProjectsAsync(request, cancellationToken),
            await FindAsync(new SearchSource<Team, TeamSummary>(SearchKind.Team, db.Teams, TeamSummary.From), request, cancellationToken),
            await FindAsync(new SearchSource<Person, PersonSummary>(SearchKind.Person, db.People.Where(person => person.DeactivatedAt == null), PersonSummary.From), request, cancellationToken));
    }

    private async Task<SearchGroup<TaskResult>> FindTasksAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        if (!request.Includes(SearchKind.Task))
            return SearchGroup<TaskResult>.Empty;

        List<FoundTask> found = await new TaskSearch(db).Find(request).ToListAsync(cancellationToken);
        long[] shownIds = found.OrderByDescending(task => task.IsNamed).ThenByDescending(task => task.Id).Take(request.Take).Select(task => task.Id).ToArray();
        Dictionary<long, TaskItem> shown = await db.Tasks.AsNoTracking().Where(task => shownIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(request.Scope, shownIds, cancellationToken)).ToDictionary(page => page.Id, page => page.PageProjectId);
        long[] projectIds = pages.Values.OfType<long>().Distinct().ToArray();
        Dictionary<long, Project> projects = await db.Projects.AsNoTracking().Where(project => projectIds.Contains(project.Id)).ToDictionaryAsync(project => project.Id, cancellationToken);
        List<TaskResult> results = shownIds.Where(id => shown.ContainsKey(id) && pages.ContainsKey(id)).Select(id => TaskResult.From(shown[id], pages[id] is { } projectId ? projects.GetValueOrDefault(projectId) : null)).ToList();
        return new SearchGroup<TaskResult>(results, found.Count - (shownIds.Length - results.Count));
    }

    private async Task<SearchGroup<ProjectSummary>> FindProjectsAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        HashSet<long> pinned = await db.PinnedProjectIdsAsync(request.Scope, cancellationToken);
        IQueryable<Project> readable = db.Projects.Include(project => project.Team).Where(request.Scope.Projects);
        return await FindAsync(new SearchSource<Project, ProjectSummary>(SearchKind.Project, readable, project => ProjectSummary.From(project, pinned.Contains(project.Id))), request, cancellationToken);
    }

    private static async Task<SearchGroup<TResult>> FindAsync<TRow, TResult>(SearchSource<TRow, TResult> source, SearchRequest request, CancellationToken cancellationToken)
        where TRow : class, INamed, ISearchable
    {
        if (!request.Includes(source.Kind))
            return SearchGroup<TResult>.Empty;

        IQueryable<TRow> found = source.Rows.MatchingAll(row => row.SearchText, request.Terms);
        int total = await found.CountAsync(cancellationToken);
        List<TRow> shown = await found.AsNoTracking().OrderBy(row => row.Name).ThenBy(row => row.Id).Take(request.Take).ToListAsync(cancellationToken);
        return new SearchGroup<TResult>(shown.Select(source.Show).ToList(), total);
    }
}
