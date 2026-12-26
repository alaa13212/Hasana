using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

/// <summary>Finds the tasks a person may read that have every word of a search somewhere in their texts.</summary>
internal sealed class TaskSearch(HasanaDbContext db)
{
    /// <summary>How many places a word may be found in for the tasks holding it to be looked up by their ids.</summary>
    private const int RARE_LIMIT = 1000;

    /// <summary>The ids of the tasks <see cref="Find" /> finds that <paramref name="request" /> shows, in order, and how many it finds in all.</summary>
    public async Task<FoundTasks> ReadAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> found = Find(request);
        if (await RareIdsAsync(request, cancellationToken) is { } rareIds)
            found = found.Where(task => rareIds.Contains(task.Id));

        List<long> shownIds = new();
        int total = 0;
        await foreach (long id in found.Select(task => task.Id).AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (total >= request.Skip && shownIds.Count < request.Take)
                shownIds.Add(id);

            total++;
        }

        return new FoundTasks([.. shownIds], total);
    }

    /// <summary>
    ///     The tasks the searcher of <paramref name="request" /> may read that pass its filter and have every one of its words, those with
    ///     the words in their name first, the newest first among each.
    /// </summary>
    public IOrderedQueryable<TaskItem> Find(SearchRequest request)
    {
        (ReadScope scope, IReadOnlyList<SearchTerm> terms) = (request.Scope, request.Terms);
        IQueryable<TaskItem> found = db.Tasks.Where(scope.Tasks);
        if (request.Passes is { } passes)
            found = found.Where(passes);

        foreach (SearchTerm term in terms)
        {
            IQueryable<long> ids = IdsOfTasksWith(term, scope);
            found = found.Where(task => ids.Contains(task.Id));
        }

        return terms.Count == 0
            ? found.OrderByDescending(task => task.Id)
            : found.OrderByDescending(SearchExtensions.MatchesAll<TaskItem>(task => task.NameSearchText, terms)).ThenByDescending(task => task.Id);
    }

    /// <summary>The ids of every task that has the first word of <paramref name="request" /> found in at most <see cref="RARE_LIMIT" /> places; null when it has no such word.</summary>
    private async Task<long[]?> RareIdsAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        foreach (SearchTerm term in request.Terms)
        {
            long[] ids = await IdsOfTasksWith(term, request.Scope).Take(RARE_LIMIT + 1).ToArrayAsync(cancellationToken);
            if (ids.Length <= RARE_LIMIT)
                return ids;
        }

        return null;
    }

    /// <summary>The ids of the tasks that have <paramref name="term" /> in one of their texts <paramref name="scope" /> may read, once for each such text.</summary>
    private IQueryable<long> IdsOfTasksWith(SearchTerm term, ReadScope scope)
    {
        IQueryable<long> own = db.Tasks.Matching(task => task.SearchText, term).Select(task => task.Id);
        IQueryable<long> comments = db.Comments.Where(comment => comment.DeletedAt == null).Matching(comment => comment.SearchText, term).Select(comment => comment.TaskId);
        IQueryable<long> attachments = db.Attachments.Where(attachment => !attachment.IsDraft && attachment.TaskId != null && (attachment.Comment == null || attachment.Comment.DeletedAt == null)).Matching(attachment => attachment.SearchText, term).Select(attachment => attachment.TaskId!.Value);
        IQueryable<long> verdicts = db.ReviewVerdicts.Matching(verdict => verdict.SearchText, term).Select(verdict => verdict.Round.Deliverable.Review.TaskId);
        IQueryable<long> deliverables = db.Deliverables.Matching(deliverable => deliverable.SearchText, term).Select(deliverable => deliverable.Review.TaskId);
        IQueryable<long> questions = db.DecisionRounds.Matching(round => round.SearchText, term).Select(round => round.Request.TaskId);
        IQueryable<long> options = db.DecisionOptions.Matching(option => option.SearchText, term).Select(option => option.Round.Request.TaskId);
        return own.Concat(comments).Concat(attachments).Concat(verdicts).Concat(deliverables).Concat(questions).Concat(options).Concat(FieldValues(term, scope));
    }

    /// <summary>The ids of the tasks with <paramref name="term" /> in a text field the task pane shows to <paramref name="scope" />: one that is listed, of a project it may read that lists the task or a task above it.</summary>
    private IQueryable<long> FieldValues(SearchTerm term, ReadScope scope)
    {
        return from value in db.TaskFieldValues.Matching(item => item.SearchText, term)
               join field in db.CustomFields.Where(item => !item.IsOffList) on value.CustomFieldId equals field.Id
               where db.Projects.Where(scope.Projects).Any(project => project.Id == field.ProjectId)
                     && (db.TaskHomes.Any(home => home.TaskId == value.TaskId && home.ProjectId == field.ProjectId)
                         || db.TaskAncestors.Any(above => above.TaskId == value.TaskId && db.TaskHomes.Any(home => home.TaskId == above.AncestorId && home.ProjectId == field.ProjectId)))
               select value.TaskId;
    }
}
