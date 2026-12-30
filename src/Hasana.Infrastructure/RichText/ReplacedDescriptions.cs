using System.Linq.Expressions;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class ReplacedDescriptions(HasanaDbContext db, IVisibility visibility, ITaskReaders taskReaders, IChangeActor actor, INoticeProducer notices, TimeProvider clock) : IReplacedDescriptions
{
    public async Task TellAsync(DescriptionReplacement replacement, CancellationToken cancellationToken)
    {
        if (replacement.Revision is null || actor.PersonId is not { } writerId)
            return;

        SaveTurn turn = replacement.Written.Turn;
        long[] lostIds = (await FindLostAsync(replacement, cancellationToken)).OfType<long>().Where(id => id != writerId).Distinct().ToArray();
        if (lostIds.Length == 0)
            return;

        if (turn.IsNumbered)
        {
            List<long> toldIds = await db.InboxItems.Where(item => lostIds.Contains(item.RecipientId) && item.ReplacedDescription!.EditorId == turn.EditorId)
                .Select(item => item.RecipientId).ToListAsync(cancellationToken);
            lostIds = lostIds.Except(toldIds).ToArray();
        }

        Notice notice = await NoticeOfAsync(replacement.Item, cancellationToken) with { ReplacedDescription = ReplacedDescription.Of(replacement.Revision, turn) };
        await notices.ProduceDescriptionReplacedAsync(new ReplacedDescriptionNotice(notice, await ReadersAmongAsync(lostIds, notice, cancellationToken)), cancellationToken);
    }

    /// <summary>The ids of the people whose saved words <paramref name="replacement" /> dropped, its writer perhaps among them.</summary>
    private async Task<IEnumerable<long?>> FindLostAsync(DescriptionReplacement replacement, CancellationToken cancellationToken)
    {
        (IDescribed item, string previous, WrittenText written, _) = replacement;
        if (actor.IsAgent)
            return previous.WordsRarerIn(item.Description).Count == 0 ? [] : [await FindLastWriterAsync(item, previous, cancellationToken)];

        if (written.StartedFrom is not { } startedFrom)
            return [];

        List<EarlierDescription> since = await EarlierOn(item).Where(change => change.Version > startedFrom && change.WriterId != null).ToListAsync(cancellationToken);
        return since.Where(change => change.IsLostBetween(previous, item.Description, cancellationToken)).Select(change => change.WriterId);
    }

    /// <summary>The id of the person who made the description of <paramref name="item" /> say <paramref name="previous" />, or added the task with it; null for nobody known.</summary>
    private async Task<long?> FindLastWriterAsync(IDescribed item, string previous, CancellationToken cancellationToken)
    {
        EarlierDescription? last = await EarlierOn(item).Where(change => change.Version < item.DescriptionVersion).OrderByDescending(change => change.Version).FirstOrDefaultAsync(cancellationToken);
        if (last is not null)
            return last.After == previous ? last.WriterId : null;

        return item is TaskItem task
            ? await db.TaskActivities.Where(entry => entry.TaskId == task.Id).OrderBy(entry => entry.At).ThenBy(entry => entry.Id).Select(entry => entry.ActorId).FirstOrDefaultAsync(cancellationToken)
            : null;
    }

    /// <summary>The changes the history of the description of <paramref name="item" /> keeps.</summary>
    private IQueryable<EarlierDescription> EarlierOn(IDescribed item) => item switch
    {
        TaskItem task => db.DescriptionRevisions.Where(change => change.Activity.TaskId == task.Id)
            .Select(change => new EarlierDescription { WriterId = change.Activity.ActorId, Version = change.Version, Before = change.Before, After = change.After }),
        Project project => db.ProjectDescriptionRevisions.Where(change => change.Activity.ProjectId == project.Id)
            .Select(change => new EarlierDescription { WriterId = change.Activity.ActorId, Version = change.Version, Before = change.Before, After = change.After }),
        Goal goal => db.GoalDescriptionRevisions.Where(change => change.Activity.GoalId == goal.Id)
            .Select(change => new EarlierDescription { WriterId = change.Activity.ActorId, Version = change.Version, Before = change.Before, After = change.After }),
        ProjectTemplate template => db.TemplateDescriptionChanges.Where(change => change.ProjectTemplateId == template.Id)
            .Select(change => new EarlierDescription { WriterId = change.ActorId, Version = change.Version, Before = change.Before, After = change.After }),
        TaskTemplateTask task => db.TemplateDescriptionChanges.Where(change => change.TemplateTaskId == task.Id)
            .Select(change => new EarlierDescription { WriterId = change.ActorId, Version = change.Version, Before = change.Before, After = change.After }),
        _ => throw new InvalidOperationException($"{item.GetType().Name} keeps no history of its description."),
    };

    /// <summary>The notice that a description of <paramref name="item" /> was replaced.</summary>
    private async Task<Notice> NoticeOfAsync(IDescribed item, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.TemplateDescriptionReplaced, ActorId = actor.RequirePersonId(), At = clock.GetUtcNow() };
        switch (item)
        {
            case TaskItem task:
                return notice with { Kind = NoticeKind.DescriptionReplaced, TaskId = task.Id };
            case Project project:
                return notice with { Kind = NoticeKind.ProjectDescriptionReplaced, ProjectId = project.Id };
            case Goal goal:
                return notice with { Kind = NoticeKind.GoalDescriptionReplaced, GoalId = goal.Id };
            case TaskTemplateTask task:
                TaskTemplate home = await db.TaskTemplates.SingleAsync(template => template.Id == task.TaskTemplateId, cancellationToken);
                return notice with { TaskTemplateId = home.Id, ProjectId = home.ProjectId, ProjectTemplateId = home.ProjectTemplateId };
            default:
                return notice with { ProjectTemplateId = ((ProjectTemplate)item).Id };
        }
    }

    /// <summary>Those of <paramref name="personIds" /> who may read what <paramref name="notice" /> is about.</summary>
    private async Task<long[]> ReadersAmongAsync(long[] personIds, Notice notice, CancellationToken cancellationToken)
    {
        if (personIds.Length == 0)
            return [];

        if (notice.TaskId is { } taskId)
            return personIds.Except(await taskReaders.FindOutsidersAsync(personIds, taskId, cancellationToken)).ToArray();

        IReadOnlyList<ReadScope> scopes = await visibility.GetScopesOfAsync(personIds, cancellationToken);
        return notice switch
        {
            { ProjectId: { } projectId } => await ReadersOfAsync(db.Projects.Where(project => project.Id == projectId), scope => scope.Projects),
            { GoalId: { } goalId } => await ReadersOfAsync(db.Goals.Where(goal => goal.Id == goalId), scope => scope.Goals),
            _ => await ReadersOfAsync(db.ProjectTemplates.Where(template => template.Id == notice.ProjectTemplateId), scope => scope.ProjectTemplates),
        };

        Task<long[]> ReadersOfAsync<TItem>(IQueryable<TItem> item, Func<ReadScope, Expression<Func<TItem, bool>>> readable) =>
            scopes.Select(scope => item.Where(readable(scope)).Select(_ => scope.PersonId)).Aggregate(Queryable.Concat).ToArrayAsync(cancellationToken);
    }
}
