using Hasana.Application.Decisions;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDecisionsReader(HasanaDbContext db, IVisibility visibility) : IProjectDecisionsReader
{
    public async Task<IReadOnlyList<ProjectDecision>> ReadAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<DecisionRound> rounds = db.ProjectDecisionRounds(scope, query.ProjectId).AsNoTracking();
        if (query.DeciderId is { } deciderId)
            rounds = rounds.Where(round => round.DeciderId == deciderId);

        foreach (SearchTerm term in SearchFolding.Terms(query.Text))
        {
            IQueryable<long> pickedRoundIds = db.DecisionOptions.Where(option => option.IsChosen).Matching(option => option.SearchText, term).Select(option => option.RoundId);
            rounds = rounds.Where(SearchExtensions.Matches<DecisionRound>(round => round.SearchText, term).Or(round => pickedRoundIds.Contains(round.Id)));
        }

        if (!string.IsNullOrWhiteSpace(query.Source))
        {
            IQueryable<long> sourceIds = db.Tasks.ReadableNamed(scope, query.Source).Select(task => task.Id);
            rounds = rounds.Where(round => sourceIds.Contains(round.Request.TaskId));
        }

        List<DecisionRound> found = await rounds
            .Include(round => round.Request).ThenInclude(request => request.Task)
            .Include(round => round.Options.Where(option => option.IsChosen))
            .Include(round => round.Decider)
            .OrderByDescending(round => round.DecidedAt).ThenByDescending(round => round.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        return found.Select(ProjectDecision.From).ToList();
    }
}
