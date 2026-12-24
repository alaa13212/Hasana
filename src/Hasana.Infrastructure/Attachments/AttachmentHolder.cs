using System.Linq.Expressions;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>
///     What holds an attachment: a project, as its Key resource, or a task, or, while the answers to a Form it was uploaded for are not sent, the project of the Form,
///     null when that is deleted.
/// </summary>
internal sealed record AttachmentHolder(long? TaskId, long? ProjectId, long? FormProjectId = null)
{
    /// <summary>The holder of an attachment.</summary>
    public static Expression<Func<Attachment, AttachmentHolder>> Of { get; } = attachment =>
        new AttachmentHolder(attachment.TaskId, attachment.ProjectId, attachment.Form == null ? null : attachment.Form.ProjectId);

    /// <summary>What a change to the attachment changes for who watches.</summary>
    public LiveItem Item => ProjectId is { } projectId ? new LiveItem(LiveItemKind.Project, projectId) : new LiveItem(LiveItemKind.Task, TaskId!.Value);
}
