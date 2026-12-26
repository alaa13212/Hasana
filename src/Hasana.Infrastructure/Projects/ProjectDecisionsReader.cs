using System.Linq.Expressions;
using Hasana.Application.Decisions;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDecisionsReader(HasanaDbContext db, IVisibility visibility, IRecordedDecisionTasks linkedTasks, IRichText richText, ICurrentSession session) : IProjectDecisionsReader
{
    public Task<IReadOnlyList<ProjectDecisionEntry>> ReadAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken) =>
        ReadEntriesAsync(new DecisionsRead(query, count, IsSuperseded: false), cancellationToken);

    public Task<IReadOnlyList<ProjectDecisionEntry>> ReadSupersededAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken) =>
        ReadEntriesAsync(new DecisionsRead(query, count, IsSuperseded: true), cancellationToken);

    public async Task<int> CountSupersededAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await Rounds(scope, query).OfSupersededRequests().CountAsync(cancellationToken)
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
        List<DecisionRound> asked = await Rounds(scope, query)
            .OfSupersededRequests(isSuperseded)
            .Include(round => round.Request).ThenInclude(request => request.Task)
            .Include(round => round.Request).ThenIncludeSuperseding()
            .Include(round => round.Options.Where(option => option.IsChosen))
            .Include(round => round.Decider)
            .AsSplitQuery()
            .OrderByDescending(round => round.DecidedAt).ThenByDescending(round => round.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        IReadOnlySet<long> readableProjectIds = await db.ReadableSupersedingProjectsAsync(scope, asked.Select(round => round.Request), cancellationToken);
        IReadOnlyList<string> words = await ReadWordsAsync(asked, cancellationToken);
        List<RecordedDecision> recorded = await Recorded(scope, query)
            .Where(decision => decision.WithdrawnAt == null)
            .Superseded(isSuperseded)
            .OrderByDescending(decision => decision.ListedAt).ThenByDescending(decision => decision.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
        LinkedTasks tasks = await TasksOfAsync(scope, recorded, cancellationToken);
        return asked.Zip(words, (round, said) => (At: round.DecidedAt!.Value, Entry: ProjectDecisionEntry.From(ProjectDecision.From(round, new ProjectDecisionReading(said, readableProjectIds)))))
            .Concat(recorded.Select(decision => (At: decision.ListedAt, Entry: ProjectDecisionEntry.From(RecordedDecisionSummary.From(decision, tasks.Distinct(decision.Tasks.Select(link => link.TaskId)))))))
            .OrderByDescending(item => item.At)
            .Take(count)
            .Select(item => item.Entry)
            .ToList();
    }

    /// <summary>What the decider said in each of <paramref name="rounds" />, in their order: as HTML, or as Markdown when an agent reads.</summary>
    private Task<IReadOnlyList<string>> ReadWordsAsync(IReadOnlyList<DecisionRound> rounds, CancellationToken cancellationToken)
    {
        List<string> answers = rounds.Select(round => round.Answer).ToList();
        return session.IsAgent ? richText.NameAllForAgentAsync(answers, isAddressKept: false, cancellationToken) : richText.RenderAllAsync(answers, cancellationToken);
    }

    /// <summary>Reads each task <paramref name="decisions" /> link as the reader sees it.</summary>
    private Task<LinkedTasks> TasksOfAsync(ReadScope scope, IReadOnlyList<RecordedDecision> decisions, CancellationToken cancellationToken) =>
        linkedTasks.ReadAsync(scope, decisions.SelectMany(decision => decision.Tasks).Select(link => link.TaskId).Distinct().ToArray(), cancellationToken);

    /// <summary>The deciding rounds of the project on readable tasks that pass the filters of <paramref name="query" />.</summary>
    private IQueryable<DecisionRound> Rounds(ReadScope scope, ProjectDecisionsQuery query)
    {
        IQueryable<DecisionRound> rounds = db.ProjectDecisionRounds(scope, query.ProjectId).AsNoTracking();
        if (query.Origin == DecisionOrigin.Recorded)
            return rounds.Where(_ => false);

        if (query.DeciderIds.Count > 0)
            rounds = rounds.Where(round => query.DeciderIds.Contains(round.DeciderId!.Value));

        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(query.Text);
        if (terms.Count > 0)
            rounds = rounds.Where(terms.Select(Holds).Aggregate((every, next) => every.And(next)).Or(IsAskedOn(terms)));

        IReadOnlyList<SearchTerm> sourceTerms = SearchFolding.Terms(query.Source);
        return sourceTerms.Count == 0 ? rounds : rounds.Where(IsAskedOn(sourceTerms));
    }

    /// <summary>Whether a round's words or the option chosen in it hold <paramref name="term" />.</summary>
    private Expression<Func<DecisionRound, bool>> Holds(SearchTerm term)
    {
        IQueryable<DecisionOption> picked = db.DecisionOptions.Where(option => option.IsChosen).Matching(option => option.SearchText, term);
        return SearchExtensions.Matches<DecisionRound>(round => round.SearchText, term).Or(round => picked.Any(option => option.RoundId == round.Id));
    }

    /// <summary>Whether a round was asked on a task whose name has every one of <paramref name="terms" />.</summary>
    private static Expression<Func<DecisionRound, bool>> IsAskedOn(IReadOnlyList<SearchTerm> terms) => SearchExtensions.MatchesAll<DecisionRound>(round => round.Request.Task.NameSearchText, terms);

    /// <summary>The Recorded decisions of the project that pass the filters of <paramref name="query" />, read with their deciders, who withdrew them, their links and what supersedes them.</summary>
    private IQueryable<RecordedDecision> Recorded(ReadScope scope, ProjectDecisionsQuery query)
    {
        IQueryable<RecordedDecision> recorded = db.RecordedDecisions.AsNoTracking().ForSummary()
            .Include(decision => decision.Tasks)
            .AsSplitQuery()
            .Where(decision => decision.ProjectId == query.ProjectId);
        if (query.Origin == DecisionOrigin.Request)
            return recorded.Where(_ => false);

        if (query.DeciderIds.Count > 0)
            recorded = recorded.Where(decision => decision.Deciders.Any(decider => query.DeciderIds.Contains(decider.PersonId)));

        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(query.Text);
        if (terms.Count > 0)
            recorded = recorded.Where(SearchExtensions.MatchesAll<RecordedDecision>(decision => decision.SearchText, terms).Or(IsLinkedTo(scope, query.Text)));

        return string.IsNullOrWhiteSpace(query.Source) ? recorded : recorded.Where(IsLinkedTo(scope, query.Source));
    }

    /// <summary>Whether a Recorded decision links a readable task whose name has <paramref name="words" />, or one merged into such a task.</summary>
    private Expression<Func<RecordedDecision, bool>> IsLinkedTo(ReadScope scope, string words)
    {
        IQueryable<TaskItem> sources = db.Tasks.ReadableNamed(scope, words);
        IQueryable<TaskActivity> merges = db.TaskActivities.Where(entry => entry.Kind == ActivityKind.MergedInto && sources.Any(source => source.Id == entry.TargetId));
        return decision => decision.Tasks.Any(link => sources.Any(source => source.Id == link.TaskId) || merges.Any(entry => entry.TaskId == link.TaskId));
    }

    /// <summary>How many of the newest Decisions to read, and whether the superseded ones or the standing ones.</summary>
    private readonly record struct DecisionsRead(ProjectDecisionsQuery Query, int Count, bool IsSuperseded);
}
