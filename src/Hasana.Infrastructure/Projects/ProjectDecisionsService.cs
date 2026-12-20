using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDecisionsService(HasanaDbContext db, IProjectAccess access, IVisibility visibility, IProjectDecisionsReader reader) : IProjectDecisionsService
{
    public async Task<ProjectDecisions> GetAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        Project project = await access.RequireReadAsync(query.ProjectId, cancellationToken);
        Page<ProjectDecisionEntry> found = await ReadPagesAsync(query.Pages, count => reader.ReadAsync(query, count, cancellationToken));
        Page<ProjectDecisionEntry> superseded = await ReadPagesAsync(query.SupersededPages, count => reader.ReadSupersededAsync(query, count, cancellationToken));
        Page<RecordedDecisionSummary> withdrawn = await ReadPagesAsync(query.WithdrawnPages, count => reader.ReadWithdrawnAsync(query, count, cancellationToken));
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long?> askedDeciderIds = db.ProjectDecisionRounds(scope, query.ProjectId).Select(round => round.DeciderId);
        IQueryable<long> recordedDeciderIds = db.RecordedDecisionDeciders.Where(decider => decider.Decision.ProjectId == query.ProjectId).Select(decider => decider.PersonId);
        List<Person> deciders = await db.People.AsNoTracking()
            .Where(person => askedDeciderIds.Contains(person.Id) || recordedDeciderIds.Contains(person.Id))
            .OrderBy(person => person.Name).ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return new ProjectDecisions(found.Items, deciders.Select(PersonSummary.From).ToList(), found.HasMore, await access.CanWorkAsync(project.TeamId, cancellationToken),
            superseded.Fold(await reader.CountSupersededAsync(query, cancellationToken)), withdrawn.Fold(await reader.CountWithdrawnAsync(query, cancellationToken)));
    }

    /// <summary>The first <paramref name="pages" /> pages, at least one and at most the most a query may ask for, that <paramref name="read" /> finds, given how many to read.</summary>
    private static async Task<Page<T>> ReadPagesAsync<T>(int pages, Func<int, Task<IReadOnlyList<T>>> read)
    {
        int count = Math.Clamp(pages, 1, ProjectDecisionsQuery.MAX_PAGES) * ProjectDecisionsQuery.PAGE_SIZE;
        IReadOnlyList<T> found = await read(count + 1);
        return new Page<T>(found.Take(count).ToList(), found.Count > count);
    }

    /// <summary>The items of the first pages read, and whether more follow.</summary>
    private readonly record struct Page<T>(IReadOnlyList<T> Items, bool HasMore)
    {
        /// <summary>The page as a folded part of the list shows it, with <paramref name="count" /> found in all.</summary>
        public FoldedPage<T> Fold(int count) => new(Items, count, HasMore);
    }
}
