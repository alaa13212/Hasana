using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>
///     The files the Attachment viewer moves through, the first added first and no links: those of a task with its comments and
///     rounds, a project's Key resources, those of a Recorded decision of the project, those of a task of a Task template, or one upload for a comment not posted yet or
///     for answers to a Form not sent yet. The last two are on neither a task nor a project.
/// </summary>
public sealed record AttachmentRun(IReadOnlyList<AttachmentView> Files, long? TaskId, long? ProjectId, long? RecordedDecisionId, bool IsUnposted)
{
    /// <summary>The run <paramref name="opened" /> is in, made of <paramref name="files" />, each with whoever added it loaded.</summary>
    public static AttachmentRun From(Attachment opened, IEnumerable<Attachment> files) =>
        new(files.OrderBy(file => file.AddedAt).ThenBy(file => file.Id).Select(file => AttachmentView.From(file, false)).ToList(),
            opened.TaskId, opened.ProjectId, opened.RecordedDecisionId, opened.IsDraft);
}
