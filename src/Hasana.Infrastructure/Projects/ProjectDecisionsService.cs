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
        int count = Math.Clamp(query.Pages, 1, ProjectDecisionsQuery.MAX_PAGES) * ProjectDecisionsQuery.PAGE_SIZE;
        IReadOnlyList<ProjectDecisionEntry> found = await reader.ReadAsync(query, count + 1, cancellationToken);
        int withdrawnCount = Math.Clamp(query.WithdrawnPages, 1, ProjectDecisionsQuery.MAX_PAGES) * ProjectDecisionsQuery.PAGE_SIZE;
        IReadOnlyList<RecordedDecisionSummary> withdrawn = await reader.ReadWithdrawnAsync(query, withdrawnCount + 1, cancellationToken);
        int supersededCount = Math.Clamp(query.SupersededPages, 1, ProjectDecisionsQuery.MAX_PAGES) * ProjectDecisionsQuery.PAGE_SIZE;
        IReadOnlyList<ProjectDecisionEntry> superseded = await reader.ReadSupersededAsync(query, supersededCount + 1, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long?> askedDeciderIds = db.ProjectDecisionRounds(scope, query.ProjectId).Select(round => round.DeciderId);
        IQueryable<long> recordedDeciderIds = db.RecordedDecisionDeciders.Where(decider => decider.Decision.ProjectId == query.ProjectId).Select(decider => decider.PersonId);
        List<Person> deciders = await db.People.AsNoTracking()
            .Where(person => askedDeciderIds.Contains(person.Id) || recordedDeciderIds.Contains(person.Id))
            .OrderBy(person => person.Name).ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return new ProjectDecisions(found.Take(count).ToList(), withdrawn.Take(withdrawnCount).ToList(), deciders.Select(PersonSummary.From).ToList(), found.Count > count,
            await reader.CountWithdrawnAsync(query, cancellationToken), withdrawn.Count > withdrawnCount, await access.CanWorkAsync(project.TeamId, cancellationToken),
            superseded.Take(supersededCount).ToList(), await reader.CountSupersededAsync(query, cancellationToken), superseded.Count > supersededCount);
    }
}
