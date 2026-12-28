using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Changes to attachments, made while what holds them is held.</summary>
internal static class AttachmentHolderExtensions
{
    /// <summary>Makes a change to the attachments of <paramref name="holders" />, all projects, all tasks, all on Forms or Task templates of one project, all in project templates or on goals, or all on Private notes of one person.</summary>
    public static Task ChangeHoldersAsync(this IWorkChanges changes, IReadOnlyCollection<AttachmentHolder> holders, Func<Task> decide, CancellationToken cancellationToken)
    {
        long[] heldProjectIds = holders.Select(holder => holder.HeldProjectId).OfType<long>().ToArray();
        if (heldProjectIds.Length > 0)
            return changes.ChangeOnProjectAsync(heldProjectIds[0], decide, cancellationToken);

        if (holders.Select(holder => holder.NoteKeeperId).FirstOrDefault(keeperId => keeperId is not null) is { } noteKeeperId)
            return changes.ChangeOfPersonAsync(noteKeeperId, decide, cancellationToken);

        if (holders.All(holder => (holder.ProjectTemplateId ?? holder.GoalId) is not null))
        {
            return changes.ChangeTogetherAsync(async () =>
            {
                await decide();
                await changes.SaveSoFarAsync(cancellationToken);
            }, cancellationToken);
        }

        long[] projectIds = holders.Select(holder => holder.ProjectId).OfType<long>().Distinct().ToArray();
        return projectIds.Length > 0
            ? changes.ChangeProjectsAsync(projectIds, decide, cancellationToken)
            : changes.ChangeTasksAsync(holders.Select(holder => holder.TaskId!.Value).Distinct().ToArray(), decide, cancellationToken);
    }

    /// <summary>Makes a change to attachments, whatever holds them: once, with those rows, for each kind of holder and each project held for one. Fails once a holder stays held by another change for longer than <see cref="EachHolderChange.MaxWait" />; those changed before it keep the change.</summary>
    public static async Task ChangeEachHolderAsync(this IWorkChanges changes, EachHolderChange change, CancellationToken cancellationToken)
    {
        IQueryable<Attachment> rows = change.Rows;
        List<AttachmentHolder> holders = await rows.Select(AttachmentHolder.Of).ToListAsync(cancellationToken);
        foreach (IGrouping<(bool IsOnProject, long? HeldProjectId, bool IsInTemplate, bool IsOnNote, bool IsOnGoal), AttachmentHolder> held in holders.GroupBy(holder => (holder.ProjectId is not null, holder.HeldProjectId, holder.ProjectTemplateId is not null, holder.NoteKeeperId is not null, holder.GoalId is not null)))
        {
            IQueryable<Attachment> heldRows = held.Key switch
            {
                { HeldProjectId: { } projectId } => rows.Where(attachment => attachment.Form!.ProjectId == projectId || attachment.TaskTemplate!.ProjectId == projectId),
                { IsInTemplate: true } => rows.Where(attachment => attachment.ProjectTemplateId != null || attachment.TaskTemplate!.ProjectTemplateId != null),
                { IsOnNote: true } => rows,
                { IsOnGoal: true } => rows.Where(attachment => attachment.GoalId != null),
                { IsOnProject: true } => rows.Where(attachment => attachment.ProjectId != null),
                _ => rows.Where(attachment => attachment.TaskId != null),
            };
            await (change.MaxWait is { } limit ? changes.ChangeTogetherAsync(limit, ChangeAsync, cancellationToken) : ChangeAsync());

            Task ChangeAsync() => changes.ChangeHoldersAsync(held.ToList(), () => change.Decide(heldRows), cancellationToken);
        }
    }

    /// <summary>As <see cref="ChangeHoldersAsync" /> for one holder, refusing a caller who may not work on the project whose Key resource the attachment is.</summary>
    public static Task ChangeAsCallerAsync(this IWorkChanges changes, AttachmentHolder holder, Func<Task> decide, CancellationToken cancellationToken) =>
        holder.ProjectId is { } projectId
            ? changes.ChangeProjectAsync(projectId, decide, cancellationToken)
            : changes.ChangeHoldersAsync([holder], decide, cancellationToken);
}

/// <summary>What <see cref="AttachmentHolderExtensions.ChangeEachHolderAsync" /> does to <paramref name="Rows" />.</summary>
/// <param name="MaxWait">The longest wait for a holder that another change holds; null for no limit of its own.</param>
internal readonly record struct EachHolderChange(IQueryable<Attachment> Rows, Func<IQueryable<Attachment>, Task> Decide, TimeSpan? MaxWait = null);
