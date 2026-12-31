using System.Linq.Expressions;
using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Domain.Drafts;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

/// <summary>What sets the drafts of one <see cref="DraftKind" /> apart: one entry for each kind.</summary>
internal sealed class DraftKindFacts
{
    private static readonly TextLimit STATUS_UPDATE_LIMIT = TextLimit.OF_STATUS_UPDATE_TEXT with { IsTrimmed = false };

    private static readonly Dictionary<DraftKind, DraftKindFacts> ALL = new()
    {
        [DraftKind.Comment] = new DraftKindFacts
        {
            Unknown = Refusal.UnknownTask,
            Limit = TextLimit.OF_COMMENT,
            ItemId = draft => draft.TaskId,
            FindHeldAsync = (_, taskId, _) => Task.FromResult(new DraftHold(TaskId: taskId)),
            ReadAsync = (db, asked, cancellationToken) => db.Tasks.Where(asked.Scope.Tasks).Where(task => asked.Ids.Contains(task.Id))
                .ToDictionaryAsync(task => task.Id, task => new DraftItem(task.Name, string.Empty, task.Id, null, task.IsClosed), cancellationToken),
        },
        [DraftKind.StatusUpdate] = new DraftKindFacts
        {
            Unknown = Refusal.UnknownProject,
            Limit = STATUS_UPDATE_LIMIT,
            ItemId = draft => draft.ProjectId,
            FindHeldAsync = (_, projectId, _) => Task.FromResult(new DraftHold(ProjectId: projectId)),
            ReadAsync = (db, asked, cancellationToken) => db.Projects.Where(asked.Scope.Projects).Where(project => asked.Ids.Contains(project.Id)).Select(project => new { project.Id, project.Name })
                .ToDictionaryAsync(project => project.Id, project => new DraftItem(project.Name, string.Empty, null, project.Id, false), cancellationToken),
        },
        [DraftKind.GoalStatusUpdate] = new DraftKindFacts
        {
            Unknown = Refusal.UnknownGoal,
            Limit = STATUS_UPDATE_LIMIT,
            ItemId = draft => draft.GoalId,
            FindHeldAsync = (_, goalId, _) => Task.FromResult(new DraftHold(GoalId: goalId)),
            ReadAsync = (db, asked, cancellationToken) => db.Goals.Where(asked.Scope.Goals).Where(goal => asked.Ids.Contains(goal.Id)).Select(goal => new { goal.Id, goal.Name })
                .ToDictionaryAsync(goal => goal.Id, goal => new DraftItem(goal.Name, string.Empty, null, null, false), cancellationToken),
        },
        [DraftKind.StatusUpdateComment] = new DraftKindFacts
        {
            Unknown = Refusal.UnknownStatusUpdate,
            Limit = TextLimit.OF_COMMENT,
            ItemId = draft => draft.StatusUpdateId,
            FindHeldAsync = async (db, updateId, cancellationToken) =>
                new DraftHold(ProjectId: await db.StatusUpdates.Where(update => update.Id == updateId).Select(update => (long?)update.ProjectId).SingleOrDefaultAsync(cancellationToken)),
            ReadAsync = (db, asked, cancellationToken) => db.StatusUpdates.ReadableIn(asked.Scope).Where(update => asked.Ids.Contains(update.Id))
                .Select(update => new { update.Id, update.Title, update.ProjectId, ProjectName = update.Project.Name })
                .ToDictionaryAsync(update => update.Id, update => new DraftItem(update.ProjectName, update.Title, null, update.ProjectId, false), cancellationToken),
        },
        [DraftKind.Verdict] = new DraftKindFacts
        {
            Unknown = Refusal.UnknownDeliverable,
            Limit = TextLimit.OF_VERDICT_COMMENT with { IsTrimmed = false },
            ItemId = draft => draft.DeliverableId,
            FindHeldAsync = async (db, deliverableId, cancellationToken) =>
                new DraftHold(TaskId: await db.Deliverables.Where(deliverable => deliverable.Id == deliverableId).Select(deliverable => (long?)deliverable.Review.TaskId).SingleOrDefaultAsync(cancellationToken)),
            ReadAsync = async (db, asked, cancellationToken) =>
            {
                var deliverables = await db.Deliverables.WherePart(deliverable => deliverable.Review.Task, asked.Scope.Tasks).Where(deliverable => asked.Ids.Contains(deliverable.Id))
                    .Select(deliverable => new { deliverable.Id, deliverable.Review.TaskId, TaskName = deliverable.Review.Task.Name }).ToListAsync(cancellationToken);
                IReadOnlyDictionary<long, DeliverableHeading> headings = await db.ReadHeadingsAsync(deliverables.Select(deliverable => deliverable.Id).ToList(), cancellationToken);
                return deliverables.Where(deliverable => headings.ContainsKey(deliverable.Id)).ToDictionary(deliverable => deliverable.Id, deliverable => new DraftItem(deliverable.TaskName, string.Empty, deliverable.TaskId, null, false)
                {
                    Deliverable = headings.TellingOf(deliverable.Id),
                });
            },
        },
        [DraftKind.Form] = new DraftKindFacts
        {
            Unknown = Refusal.UnknownForm,
            Limit = TextLimit.OF_FORM_ANSWERS,
            ItemId = draft => draft.FormId,
            FindHeldAsync = async (db, formId, cancellationToken) =>
                new DraftHold(ProjectId: await db.Forms.Where(form => form.Id == formId).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken)),
            ReadAsync = (db, asked, cancellationToken) => db.Forms.Where(form => asked.Ids.Contains(form.Id)).Select(form => new { form.Id, form.Name })
                .ToDictionaryAsync(form => form.Id, form => new DraftItem(form.Name, string.Empty, null, null, false), cancellationToken),
        },
    };

    /// <summary>The refusal for an item the caller may not read or that is gone.</summary>
    public required Refusal Unknown { get; init; }

    /// <summary>How long the text may be: as long as the text that is posted.</summary>
    public required TextLimit Limit { get; init; }

    /// <summary>The id of the item a draft of this kind belongs to; null for a draft of any other kind.</summary>
    public required Expression<Func<Draft, long?>> ItemId { get; init; }

    /// <summary>Finds the row that posting the text on the item with an id holds.</summary>
    public required Func<HasanaDbContext, long, CancellationToken, Task<DraftHold>> FindHeldAsync { get; init; }

    /// <summary>Reads the items asked for by their ids; one the caller may not read, or that is gone, is left out.</summary>
    public required Func<HasanaDbContext, AskedDraftItems, CancellationToken, Task<Dictionary<long, DraftItem>>> ReadAsync { get; init; }

    /// <summary>The facts of <paramref name="kind" />; null for a value that is no kind.</summary>
    public static DraftKindFacts? Find(DraftKind kind) => ALL.GetValueOrDefault(kind);

    /// <summary>The facts of <paramref name="kind" />, which is one of the kinds.</summary>
    public static DraftKindFacts Of(DraftKind kind) => ALL[kind];
}
