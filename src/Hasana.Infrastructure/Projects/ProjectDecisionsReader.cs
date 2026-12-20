using Hasana.Application.Decisions;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDecisionsReader(HasanaDbContext db, IVisibility visibility) : IProjectDecisionsReader
{
    public async Task<IReadOnlyList<ProjectDecisionEntry>> ReadAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<DecisionRound> asked = await Rounds(scope, query)
            .Include(round => round.Request).ThenInclude(request => request.Task)
            .Include(round => round.Options.Where(option => option.IsChosen))
            .Include(round => round.Decider)
            .OrderByDescending(round => round.DecidedAt).ThenByDescending(round => round.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        List<RecordedDecision> recorded = await Recorded(scope, query).Where(decision => decision.WithdrawnAt == null)
            .OrderByDescending(decision => decision.ListedAt).ThenByDescending(decision => decision.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        Func<long, RecordedDecisionTaskView> taskOf = await TasksOfAsync(scope, recorded, cancellationToken);
        return asked.Select(round => (At: round.DecidedAt!.Value, Entry: ProjectDecisionEntry.From(ProjectDecision.From(round))))
            .Concat(recorded.Select(decision => (At: decision.ListedAt, Entry: ProjectDecisionEntry.From(RecordedDecisionSummary.From(decision, taskOf)))))
            .OrderByDescending(item => item.At)
            .Take(count)
            .Select(item => item.Entry)
            .ToList();
    }

    public async Task<IReadOnlyList<RecordedDecisionSummary>> ReadWithdrawnAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<RecordedDecision> withdrawn = await Recorded(scope, query).Where(decision => decision.WithdrawnAt != null)
            .OrderByDescending(decision => decision.WithdrawnAt).ThenByDescending(decision => decision.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        Func<long, RecordedDecisionTaskView> taskOf = await TasksOfAsync(scope, withdrawn, cancellationToken);
        return withdrawn.Select(decision => RecordedDecisionSummary.From(decision, taskOf)).ToList();
    }

    public async Task<int> CountWithdrawnAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await Recorded(scope, query).CountAsync(decision => decision.WithdrawnAt != null, cancellationToken);
    }

    /// <summary>Names each task <paramref name="decisions" /> link as the reader sees it: by name when they may read it, else as private.</summary>
    private async Task<Func<long, RecordedDecisionTaskView>> TasksOfAsync(ReadScope scope, IReadOnlyList<RecordedDecision> decisions, CancellationToken cancellationToken)
    {
        long[] linkedIds = decisions.SelectMany(decision => decision.Tasks).Select(link => link.TaskId).Distinct().ToArray();
        Dictionary<long, RecordedDecisionTaskView> readable = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => linkedIds.Contains(task.Id))
            .ToDictionaryAsync(task => task.Id, RecordedDecisionTaskView.From, cancellationToken);
        return taskId => readable.GetValueOrDefault(taskId) ?? RecordedDecisionTaskView.Private;
    }

    /// <summary>The deciding rounds of the project on readable tasks that pass the filters of <paramref name="query" />.</summary>
    private IQueryable<DecisionRound> Rounds(ReadScope scope, ProjectDecisionsQuery query)
    {
        IQueryable<DecisionRound> rounds = db.ProjectDecisionRounds(scope, query.ProjectId).AsNoTracking();
        if (query.DeciderId is { } deciderId)
            rounds = rounds.Where(round => round.DeciderId == deciderId);

        foreach (SearchTerm term in SearchFolding.Terms(query.Text))
        {
            IQueryable<long> pickedRoundIds = db.DecisionOptions.Where(option => option.IsChosen).Matching(option => option.SearchText, term).Select(option => option.RoundId);
            rounds = rounds.Where(SearchExtensions.Matches<DecisionRound>(round => round.SearchText, term).Or(round => pickedRoundIds.Contains(round.Id)));
        }

        if (string.IsNullOrWhiteSpace(query.Source))
            return rounds;

        IQueryable<long> sourceIds = db.Tasks.ReadableNamed(scope, query.Source).Select(task => task.Id);
        return rounds.Where(round => sourceIds.Contains(round.Request.TaskId));
    }

    /// <summary>The Recorded decisions of the project that pass the filters of <paramref name="query" />, read with their deciders, who withdrew them and their links.</summary>
    private IQueryable<RecordedDecision> Recorded(ReadScope scope, ProjectDecisionsQuery query)
    {
        IQueryable<RecordedDecision> recorded = db.RecordedDecisions.AsNoTracking()
            .Include(decision => decision.Deciders).ThenInclude(decider => decider.Person)
            .Include(decision => decision.WithdrawnBy)
            .Include(decision => decision.Tasks)
            .AsSplitQuery()
            .Where(decision => decision.ProjectId == query.ProjectId);
        if (query.DeciderId is { } deciderId)
            recorded = recorded.Where(decision => decision.Deciders.Any(decider => decider.PersonId == deciderId));

        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(query.Text);
        if (terms.Count > 0)
            recorded = recorded.MatchingAll(decision => decision.SearchText, terms);

        if (string.IsNullOrWhiteSpace(query.Source))
            return recorded;

        IQueryable<long> sourceIds = db.Tasks.ReadableNamed(scope, query.Source).Select(task => task.Id);
        return recorded.Where(decision => decision.Tasks.Any(link => sourceIds.Contains(link.TaskId)));
    }
}
