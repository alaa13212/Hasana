using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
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
        await access.RequireReadAsync(query.ProjectId, cancellationToken);
        int count = Math.Clamp(query.Pages, 1, int.MaxValue / ProjectDecisionsQuery.PAGE_SIZE - 1) * ProjectDecisionsQuery.PAGE_SIZE;
        IReadOnlyList<ProjectDecision> found = await reader.ReadAsync(query, count + 1, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long?> deciderIds = db.ProjectDecisionRounds(scope, query.ProjectId).Select(round => round.DeciderId);
        List<Person> deciders = await db.People.AsNoTracking()
            .Where(person => deciderIds.Contains(person.Id))
            .OrderBy(person => person.Name).ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return new ProjectDecisions(found.Take(count).ToList(), deciders.Select(PersonSummary.From).ToList(), found.Count > count);
    }
}
