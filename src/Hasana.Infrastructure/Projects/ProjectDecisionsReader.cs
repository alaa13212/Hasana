using Hasana.Application.Decisions;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDecisionsReader(HasanaDbContext db, IVisibility visibility, IRecordedDecisionTasks linkedTasks) : IProjectDecisionsReader
{
    public Task<IReadOnlyList<ProjectDecisionEntry>> ReadAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken) =>
        ReadEntriesAsync(new DecisionsRead(query, count, IsSuperseded: false), cancellationToken);

    public Task<IReadOnlyList<ProjectDecisionEntry>> ReadSupersededAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken) =>
        ReadEntriesAsync(new DecisionsRead(query, count, IsSuperseded: true), cancellationToken);

    public async Task<int> CountSupersededAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> supersededRequestIds = SupersededRequestIds();
        return await Rounds(scope, query).CountAsync(round => supersededRequestIds.Contains(round.RequestId), cancellationToken)
               + await Recorded(scope, query).Where(decision => decision.WithdrawnAt == null).Superseded().CountAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RecordedDecisionSummary>> ReadWithdrawnAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<RecordedDecision> withdrawn = await Recorded(scope, query).Where(decision => decision.WithdrawnAt != null)
            .OrderByDescending(decision => decision.WithdrawnAt).ThenByDescending(decision => decision.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        LinkedTasks tasks = await TasksOfAsync(scope, withdrawn, cancellationToken);
        return withdrawn.Select(decision => RecordedDecisionSummary.From(decision, tasks.Distinct(decision.Tasks.Select(link => link.TaskId)))).ToList();
    }

    public async Task<int> CountWithdrawnAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await Recorded(scope, query).CountAsync(decision => decision.WithdrawnAt != null, cancellationToken);
    }

    /// <summary>The newest Decisions <paramref name="read" /> asks for, on readable tasks and Recorded decisions not withdrawn, superseded or standing as it says.</summary>
    private async Task<IReadOnlyList<ProjectDecisionEntry>> ReadEntriesAsync(DecisionsRead read, CancellationToken cancellationToken)
    {
        (ProjectDecisionsQuery query, int count, bool isSuperseded) = read;
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> supersededRequestIds = SupersededRequestIds();
        List<DecisionRound> asked = await Rounds(scope, query)
            .Where(round => supersededRequestIds.Contains(round.RequestId) == isSuperseded)
            .Include(round => round.Request).ThenInclude(request => request.Task)
            .Include(round => round.Request).ThenIncludeSuperseding()
            .Include(round => round.Options.Where(option => option.IsChosen))
            .Include(round => round.Decider)
            .AsSplitQuery()
            .OrderByDescending(round => round.DecidedAt).ThenByDescending(round => round.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        List<RecordedDecision> recorded = await Recorded(scope, query)
            .Where(decision => decision.WithdrawnAt == null)
            .Superseded(isSuperseded)
            .OrderByDescending(decision => decision.ListedAt).ThenByDescending(decision => decision.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        LinkedTasks tasks = await TasksOfAsync(scope, recorded, cancellationToken);
        return asked.Select(round => (At: round.DecidedAt!.Value, Entry: ProjectDecisionEntry.From(ProjectDecision.From(round))))
            .Concat(recorded.Select(decision => (At: decision.ListedAt, Entry: ProjectDecisionEntry.From(RecordedDecisionSummary.From(decision, tasks.Distinct(decision.Tasks.Select(link => link.TaskId)))))))
            .OrderByDescending(item => item.At)
            .Take(count)
            .Select(item => item.Entry)
            .ToList();
    }

    /// <summary>Reads each task <paramref name="decisions" /> link as the reader sees it.</summary>
    private Task<LinkedTasks> TasksOfAsync(ReadScope scope, IReadOnlyList<RecordedDecision> decisions, CancellationToken cancellationToken) =>
        linkedTasks.ReadAsync(scope, decisions.SelectMany(decision => decision.Tasks).Select(link => link.TaskId).Distinct().ToArray(), cancellationToken);

    /// <summary>The ids of the Decision requests a Recorded decision not withdrawn supersedes.</summary>
    private IQueryable<long> SupersededRequestIds() => db.DecisionRequests.Superseded().Select(request => request.Id);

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

    /// <summary>The Recorded decisions of the project that pass the filters of <paramref name="query" />, read with their deciders, who withdrew them, their links and what supersedes them.</summary>
    private IQueryable<RecordedDecision> Recorded(ReadScope scope, ProjectDecisionsQuery query)
    {
        IQueryable<RecordedDecision> recorded = db.RecordedDecisions.AsNoTracking()
            .IncludeSuperseding()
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
        IQueryable<long> mergedIds = db.TaskActivities.Where(entry => entry.Kind == ActivityKind.MergedInto && entry.TargetId != null && sourceIds.Contains(entry.TargetId.Value)).Select(entry => entry.TaskId);
        return recorded.Where(decision => decision.Tasks.Any(link => sourceIds.Contains(link.TaskId) || mergedIds.Contains(link.TaskId)));
    }

    /// <summary>How many of the newest Decisions to read, and whether the superseded ones or the standing ones.</summary>
    private readonly record struct DecisionsRead(ProjectDecisionsQuery Query, int Count, bool IsSuperseded);
}
