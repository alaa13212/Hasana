using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Copies the attachments of the tasks of a Task template, as added by the person with <paramref name="addedById" /> at <paramref name="addedAt" />.</summary>
internal sealed class FileCopies(LeftOutParts leftOut, long addedById, DateTimeOffset addedAt)
{
    /// <summary>What each file became, by its id; null for one left out.</summary>
    private readonly Dictionary<long, Attachment?> _copies = new();

    /// <summary>Copies of the links and the ready files on <paramref name="original" />, on nothing yet; the other files are left out.</summary>
    public IReadOnlyList<Attachment> Copy(TaskTemplateTask original)
    {
        List<Attachment> copies = new();
        foreach (Attachment file in original.Attachments)
        {
            if (file.Scan != ScanState.Ready)
            {
                _copies[file.Id] = null;
                leftOut.Add(file);
                continue;
            }

            Attachment copy = file.Copy();
            (copy.AddedById, copy.AddedAt) = (addedById, addedAt);
            _copies[file.Id] = copy;
            copies.Add(copy);
        }

        return copies;
    }

    /// <summary>The description of <paramref name="original" />, showing the copies made so far, once they are saved, in place of the files they are of, and none left out.</summary>
    public StoredText Describe(TaskTemplateTask original, IMarkdownText markdownText, CancellationToken cancellationToken) =>
        StoredText.Of(original.Description, markdownText, cancellationToken).WithAttachments(_copies.ToDictionary(file => file.Key, file => file.Value?.Id), markdownText, cancellationToken);
}
