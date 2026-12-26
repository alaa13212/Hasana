using System.Linq.Expressions;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>
///     What holds an attachment: a project, as its Key resource or a Text picture of its description, or a task, or the project that is held for it: that of the Form whose answers, not sent yet, it was uploaded
///     for, or that of the Task template it is on, null when that is deleted, or the project template that Task template or the Text picture belongs to,
///     or the person who keeps the Private note it is on, or the goal whose Text picture it is.
/// </summary>
internal sealed record AttachmentHolder(long? TaskId, long? ProjectId, long? HeldProjectId = null, long? ProjectTemplateId = null, long? NoteKeeperId = null, long? GoalId = null)
{
    /// <summary>The holder of an attachment.</summary>
    public static Expression<Func<Attachment, AttachmentHolder>> Of { get; } = attachment =>
        new AttachmentHolder(attachment.TaskId, attachment.ProjectId, attachment.Form != null ? attachment.Form.ProjectId
            : attachment.TaskTemplate == null ? null : attachment.TaskTemplate.ProjectId, attachment.TaskTemplate == null ? attachment.ProjectTemplateId : attachment.TaskTemplate.ProjectTemplateId,
            attachment.PrivateNote == null ? null : attachment.PrivateNote.PersonId, attachment.GoalId);

    /// <summary>Whether the attachment is of a Form or a template, and of no task or project.</summary>
    public bool IsOfFormOrTemplate => HeldProjectId is not null || ProjectTemplateId is not null;

    /// <summary>What a change to the attachment changes for who watches.</summary>
    public LiveItem Item => ProjectId is { } projectId ? new LiveItem(LiveItemKind.Project, projectId) : new LiveItem(LiveItemKind.Task, TaskId!.Value);
}
