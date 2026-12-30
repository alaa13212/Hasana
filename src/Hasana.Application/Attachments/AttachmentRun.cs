using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>
///     The files the Attachment viewer moves through, the first added first and no links: those of a task with its comments and rounds, of a project's
///     Key resources, of a Recorded decision, or, on neither a task nor a project, of a task of a Task template, of a Private note, the Text pictures of a
///     goal, a Form or a template, or one upload for a comment not posted, a review request not sent, answers to a Form not sent or a Task template not saved yet. Those of a project's description name the project.
/// </summary>
public sealed record AttachmentRun(IReadOnlyList<AttachmentView> Files, long? TaskId, long? ProjectId, long? RecordedDecisionId, bool IsUnposted, long? PrivateNoteId = null, long? GoalId = null)
{
    /// <summary>The run <paramref name="opened" /> is in, made of <paramref name="files" />, each with whoever added it loaded.</summary>
    public static AttachmentRun From(Attachment opened, IEnumerable<Attachment> files) =>
        new(files.OrderBy(file => file.AddedAt).ThenBy(file => file.Id).Select(file => AttachmentView.From(file, false)).ToList(),
            opened.TaskId, opened.ProjectId, opened.RecordedDecisionId, opened.IsDraft, opened.PrivateNoteId, opened.GoalId);
}
