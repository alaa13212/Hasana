using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Search;

/// <summary>Finds the tasks a person may read that have every word of a search somewhere in their texts.</summary>
internal sealed class TaskSearch(HasanaDbContext db)
{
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

    /// <summary>The ids of the tasks that have <paramref name="term" /> in one of their texts <paramref name="scope" /> may read.</summary>
    private IQueryable<long> IdsOfTasksWith(SearchTerm term, ReadScope scope)
    {
        IQueryable<long> own = db.Tasks.Matching(task => task.SearchText, term).Select(task => task.Id);
        IQueryable<long> comments = db.Comments.Where(comment => comment.DeletedAt == null).Matching(comment => comment.SearchText, term).Select(comment => comment.TaskId);
        IQueryable<long> attachments = db.ReadableAttachments(scope).Where(attachment => !attachment.IsDraft && attachment.TaskId != null).Matching(attachment => attachment.SearchText, term).Select(attachment => attachment.TaskId!.Value);
        IQueryable<long> verdicts = db.ReviewVerdicts.Matching(verdict => verdict.SearchText, term).Select(verdict => verdict.Round.Deliverable.Review.TaskId);
        IQueryable<long> deliverables = db.Deliverables.Matching(deliverable => deliverable.SearchText, term).Select(deliverable => deliverable.Review.TaskId);
        IQueryable<long> questions = db.DecisionRounds.Matching(round => round.SearchText, term).Select(round => round.Request.TaskId);
        IQueryable<long> options = db.DecisionOptions.Matching(option => option.SearchText, term).Select(option => option.Round.Request.TaskId);
        return own.Union(comments).Union(attachments).Union(verdicts).Union(deliverables).Union(questions).Union(options).Union(FieldValues(term, scope));
    }

    /// <summary>The ids of the tasks with <paramref name="term" /> in a text field the task pane shows to <paramref name="scope" />: one that is listed, of a project it may read that lists the task or a task above it.</summary>
    private IQueryable<long> FieldValues(SearchTerm term, ReadScope scope) =>
        from value in db.TaskFieldValues.Matching(item => item.SearchText, term)
        join field in db.CustomFields.Where(item => !item.IsOffList) on value.CustomFieldId equals field.Id
        where db.Projects.Where(scope.Projects).Any(project => project.Id == field.ProjectId)
              && db.TaskHomes.Any(home => home.ProjectId == field.ProjectId
                                          && (home.TaskId == value.TaskId || db.TaskAncestors.Any(above => above.TaskId == value.TaskId && above.AncestorId == home.TaskId)))
        select value.TaskId;
}
