using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;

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

    /// <summary>As <see cref="ChangeHoldersAsync" /> for one holder, refusing a caller who may not work on the project whose Key resource the attachment is.</summary>
    public static Task ChangeAsCallerAsync(this IWorkChanges changes, AttachmentHolder holder, Func<Task> decide, CancellationToken cancellationToken) =>
        holder.ProjectId is { } projectId
            ? changes.ChangeProjectAsync(projectId, decide, cancellationToken)
            : changes.ChangeHoldersAsync([holder], decide, cancellationToken);
}
