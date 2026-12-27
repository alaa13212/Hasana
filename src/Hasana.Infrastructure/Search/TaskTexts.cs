using Hasana.Application.Search;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

/// <summary>The texts of tasks that search looks in, and the parts of them that have the words of a search.</summary>
internal sealed class TaskTexts(HasanaDbContext db, ReadScope scope)
{
    /// <summary>How many texts of one place are read at most to say where the words are.</summary>
    private const int MAX_READ = 300;

    /// <summary>The name and description of every task.</summary>
    public IQueryable<TaskText> Own => db.Tasks.Select(task => new TaskText { TaskId = task.Id, SearchText = task.SearchText, Text = task.Description });

    /// <summary>The texts within tasks, less those deleted, unposted or in a field that is not shown to the searcher.</summary>
    public IReadOnlyList<TaskTextSource> Within =>
    [
        new(SearchPlace.Comment, db.Comments.Where(comment => comment.DeletedAt == null).Select(comment => new TaskText { TaskId = comment.TaskId, SearchText = comment.SearchText, Text = comment.Body }), true),
        new(SearchPlace.Attachment, db.Attachments.Where(attachment => !attachment.IsDraft && attachment.TaskId != null && (attachment.Comment == null || attachment.Comment.DeletedAt == null))
            .Select(attachment => new TaskText { TaskId = attachment.TaskId!.Value, SearchText = attachment.SearchText, Text = attachment.Name }), false),
        new(SearchPlace.Review, db.ReviewVerdicts.Select(verdict => new TaskText { TaskId = verdict.Round.Deliverable.Review.TaskId, SearchText = verdict.SearchText, Text = verdict.Comment }), true),
        new(SearchPlace.Review, db.Deliverables.Select(deliverable => new TaskText { TaskId = deliverable.Review.TaskId, SearchText = deliverable.SearchText, Text = deliverable.Name }), false),
        new(SearchPlace.Decision, db.DecisionRounds.Select(round => new TaskText { TaskId = round.Request.TaskId, SearchText = round.SearchText, Text = round.Question + "\n\n" + round.Context + "\n\n" + round.Answer }), true),
        new(SearchPlace.Decision, db.DecisionOptions.Select(option => new TaskText { TaskId = option.Round.Request.TaskId, SearchText = option.SearchText, Text = option.Name + "\n" + option.TradeOff }), false),
        new(SearchPlace.Field, FieldValues, false),
    ];

    /// <summary>The values of the text fields the task pane shows to the searcher: those listed, of a project they may read that lists the task or a task above it.</summary>
    private IQueryable<TaskText> FieldValues =>
        from value in db.TaskFieldValues
        join customField in db.CustomFields.Where(item => !item.IsOffList) on value.CustomFieldId equals customField.Id
        where db.Projects.Where(scope.Projects).Any(project => project.Id == customField.ProjectId)
              && (db.TaskHomes.Any(home => home.TaskId == value.TaskId && home.ProjectId == customField.ProjectId)
                  || db.TaskAncestors.Any(above => above.TaskId == value.TaskId && db.TaskHomes.Any(home => home.TaskId == above.AncestorId && home.ProjectId == customField.ProjectId)))
        select new TaskText { TaskId = value.TaskId, SearchText = value.SearchText, Text = value.Text ?? string.Empty };

    /// <summary>Where each of <paramref name="tasks" /> has a word of <paramref name="terms" /> that its name lacks, by the task's id.</summary>
    public async Task<IReadOnlyDictionary<long, SearchExcerpt>> FindExcerptsAsync(IReadOnlyCollection<TaskItem> tasks, IReadOnlyList<SearchTerm> terms, CancellationToken cancellationToken)
    {
        MarkdownText markdown = new() { Stop = cancellationToken };
        Dictionary<long, SearchExcerpt> excerpts = new();
        Dictionary<long, SearchTerm[]> missing = tasks
            .Select(task => (task.Id, Terms: terms.Where(term => SearchFolding.Find(task.Name, term) is null).ToArray()))
            .Where(task => task.Terms.Length > 0)
            .ToDictionary(task => task.Id, task => task.Terms);
        foreach (TaskItem task in tasks)
            Note(task.Id, () => new SearchExcerptReadout(SearchPlace.Description, markdown.TextOf(task.Description)));

        foreach (TaskTextSource source in Within)
        {
            if (missing.Count == 0)
                break;

            long[] ids = missing.Keys.ToArray();
            SearchTerm[] sought = missing.Values.SelectMany(lacking => lacking).Distinct().ToArray();
            List<TaskText> texts = await source.Texts.Where(text => ids.Contains(text.TaskId)).Where(SearchExtensions.MatchesAny<TaskText>(text => text.SearchText, sought))
                .OrderBy(text => text.TaskId).Take(MAX_READ).ToListAsync(cancellationToken);
            foreach (TaskText text in texts)
                Note(text.TaskId, () => new SearchExcerptReadout(source.Place, source.IsMarkdown ? markdown.TextOf(text.Text) : text.Text));
        }

        return excerpts;

        void Note(long taskId, Func<SearchExcerptReadout> read)
        {
            if (!missing.TryGetValue(taskId, out SearchTerm[]? lacking) || SearchExcerpt.From(read(), lacking) is not { } excerpt)
                return;

            excerpts.Add(taskId, excerpt);
            missing.Remove(taskId);
        }
    }
}
