using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Copies the attachments of the tasks of a Task template, as added by the person with <paramref name="addedById" /> at <paramref name="addedAt" />.</summary>
internal sealed class FileCopies(LeftOutParts leftOut, long addedById, DateTimeOffset addedAt)
{
    private readonly Dictionary<TaskTemplateTask, Dictionary<long, Attachment>> _copies = new();

    /// <summary>Copies of the links and the ready files on <paramref name="original" />, on nothing yet; the other files are left out.</summary>
    public IReadOnlyCollection<Attachment> Copy(TaskTemplateTask original)
    {
        Dictionary<long, Attachment> copies = _copies[original] = new();
        foreach (Attachment file in original.Attachments)
        {
            if (file.Scan != ScanState.Ready)
            {
                leftOut.Add(file);
                continue;
            }

            Attachment copy = copies[file.Id] = file.Copy();
            (copy.AddedById, copy.AddedAt) = (addedById, addedAt);
        }

        return copies.Values;
    }

    /// <summary>The description of <paramref name="original" />, showing the copies, once they are saved, in place of its own files.</summary>
    public StoredText Describe(TaskTemplateTask original, IMarkdownText markdownText) =>
        StoredText.Of(original.Description, markdownText).WithAttachments(_copies[original].ToDictionary(file => file.Key, file => file.Value.Id));
}
