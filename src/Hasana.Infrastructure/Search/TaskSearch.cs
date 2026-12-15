using System.Linq.Expressions;
using Hasana.Domain.Attachments;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

/// <summary>Finds the tasks a person may read that have every word of a search somewhere in their texts, those with the words in the name first.</summary>
internal sealed class TaskSearch(HasanaDbContext db)
{
    /// <summary>The tasks <paramref name="scope" /> may read that have every one of <paramref name="terms" />, the best match first.</summary>
    public IQueryable<TaskItem> Find(ReadScope scope, IReadOnlyList<SearchTerm> terms)
    {
        IQueryable<TaskItem> found = db.Tasks.Where(scope.Tasks);
        IQueryable<TaskItem> named = db.Tasks;
        foreach (SearchTerm term in terms)
        {
            IQueryable<long> ids = IdsOfTasksWith(term, scope);
            found = found.Where(task => ids.Contains(task.Id));
            named = named.Matching(task => task.NameSearchText, term);
        }

        IQueryable<long> namedIds = named.Select(task => task.Id);
        return found.OrderByDescending(task => namedIds.Contains(task.Id)).ThenByDescending(task => task.Id);
    }

    /// <summary>The ids of the tasks that have <paramref name="term" /> in one of their texts <paramref name="scope" /> may read.</summary>
    private IQueryable<long> IdsOfTasksWith(SearchTerm term, ReadScope scope)
    {
        IQueryable<long> own = db.Tasks.Matching(task => task.SearchText, term).Select(task => task.Id);
        IQueryable<long> comments = db.Comments.Where(comment => comment.DeletedAt == null).Matching(comment => comment.SearchText, term).Select(comment => comment.TaskId);
        IQueryable<long> attachments = db.Attachments.Where(Findable()).Matching(attachment => attachment.SearchText, term).Select(attachment => attachment.TaskId);
        IQueryable<long> verdicts = db.ReviewVerdicts.Matching(verdict => verdict.SearchText, term).Select(verdict => verdict.Round.Deliverable.Review.TaskId);
        IQueryable<long> deliverables = db.Deliverables.Matching(deliverable => deliverable.SearchText, term).Select(deliverable => deliverable.Review.TaskId);
        IQueryable<long> questions = db.DecisionRounds.Matching(round => round.SearchText, term).Select(round => round.Request.TaskId);
        IQueryable<long> options = db.DecisionOptions.Matching(option => option.SearchText, term).Select(option => option.Round.Request.TaskId);
        return own.Union(comments).Union(attachments).Union(verdicts).Union(deliverables).Union(questions).Union(options).Union(FieldValues(term, scope));
    }

    /// <summary>The attachments that are posted and not deleted, with their comment, when they have one, not deleted either.</summary>
    private Expression<Func<Attachment, bool>> Findable() =>
        attachment => !attachment.IsDraft && (attachment.CommentId == null || db.Comments.Any(comment => comment.Id == attachment.CommentId && comment.DeletedAt == null));

    /// <summary>The ids of the tasks with <paramref name="term" /> in a text field the task pane shows to <paramref name="scope" />: one that is listed, of a project it may read that lists the task or a task above it.</summary>
    private IQueryable<long> FieldValues(SearchTerm term, ReadScope scope) =>
        from value in db.TaskFieldValues.Matching(item => item.SearchText, term)
        join field in db.CustomFields.Where(item => !item.IsOffList) on value.CustomFieldId equals field.Id
        where db.Projects.Where(scope.Projects).Any(project => project.Id == field.ProjectId)
              && db.TaskHomes.Any(home => home.ProjectId == field.ProjectId
                                          && (home.TaskId == value.TaskId || db.TaskAncestors.Any(above => above.TaskId == value.TaskId && above.AncestorId == home.TaskId)))
        select value.TaskId;
}
