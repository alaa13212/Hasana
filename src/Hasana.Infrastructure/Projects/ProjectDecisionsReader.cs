using System.Linq.Expressions;
using Hasana.Application.Decisions;
using Hasana.Application.People;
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
            Expression<Func<DecisionOption, bool>> hasTerm = SearchExtensions.Matches<DecisionOption>(option => option.SearchText, term);
            IQueryable<long> pickedRoundIds = db.DecisionOptions.Where(option => option.IsChosen).Where(hasTerm).Select(option => option.RoundId);
            rounds = rounds.Where(SearchExtensions.Matches<DecisionRound>(round => round.SearchText, term).Or(round => pickedRoundIds.Contains(round.Id)));
        }

        IReadOnlyList<SearchTerm> source = SearchFolding.Terms(query.Source);
        if (source.Count > 0)
        {
            IQueryable<long> sourceIds = db.Tasks.MatchingAll(task => task.NameSearchText, source).Select(task => task.Id);
            rounds = rounds.Where(round => sourceIds.Contains(round.Request.TaskId));
        }

        var found = await rounds
            .OrderByDescending(round => round.DecidedAt).ThenByDescending(round => round.Id)
            .Take(count)
            .Select(round => new
            {
                round.RequestId,
                round.Request.TaskId,
                TaskName = round.Request.Task.Name,
                round.Question,
                Outcome = round.Outcome!.Value,
                round.Answer,
                Option = round.Options.Where(option => option.IsChosen).Select(option => option.Name).FirstOrDefault(),
                Decider = round.Decider!,
                DecidedAt = round.DecidedAt!.Value,
            })
            .ToListAsync(cancellationToken);
        return found.Select(round => new ProjectDecision(round.RequestId, round.TaskId, round.TaskName, round.Question, round.Outcome,
            round.Outcome == DecisionOutcome.Answered ? round.Answer : round.Option ?? string.Empty,
            round.Outcome == DecisionOutcome.Answered ? string.Empty : round.Answer,
            PersonSummary.From(round.Decider), round.DecidedAt)).ToList();
    }
}
