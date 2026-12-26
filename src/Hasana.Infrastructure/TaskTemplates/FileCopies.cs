using Hasana.Application.Extensions;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Copies the attachments of the tasks of a Task template, as added by the person with <paramref name="addedById" /> at <paramref name="addedAt" />.</summary>
internal sealed class FileCopies(LeftOutParts leftOut, long addedById, DateTimeOffset addedAt)
{
    /// <summary>What each file became, by its id; null for one left out.</summary>
    private readonly Dictionary<long, Attachment?> _copies = new();

    /// <summary>What each Text picture became for each task whose description shows it; null for one left out.</summary>
    private readonly Dictionary<(TaskTemplateTask Task, long PictureId), Attachment?> _pictures = new();

    /// <summary>Copies of the links and the ready files on <paramref name="original" />, on nothing yet; the other files are left out.</summary>
    public IReadOnlyList<Attachment> Copy(TaskTemplateTask original)
    {
        List<Attachment> copies = new();
        foreach (Attachment file in original.Attachments)
        {
            if ((_copies[file.Id] = CopyOf(file)) is { } copy)
                copies.Add(copy);
        }

        return copies;
    }

    /// <summary>One copy of each ready Text picture of <paramref name="template" /> that the descriptions of <paramref name="tasks" /> show, on nothing yet; the others they show are left out.</summary>
    public IReadOnlyList<Attachment> CopyPictures(TaskTemplate template, IReadOnlyCollection<TaskTemplateTask> tasks, CancellationToken cancellationToken)
    {
        List<Attachment> copies = new();
        if (template.Attachments.Count == 0)
            return copies;

        ILookup<long, TaskTemplateTask> shownBy = tasks.SelectMany(task => task.Description.ParseMarkdown(cancellationToken).AttachmentIds().Select(id => (Id: id, Task: task))).ToLookup(shown => shown.Id, shown => shown.Task);
        foreach (Attachment picture in template.Attachments.Where(file => file.IsTextPicture && shownBy.Contains(file.Id)))
        {
            Attachment? copy = CopyOf(picture);
            if (copy is not null)
                copies.Add(copy);

            foreach (TaskTemplateTask task in shownBy[picture.Id])
                _pictures[(task, picture.Id)] = copy;
        }

        return copies;
    }

    /// <summary>The description of <paramref name="original" />, showing the copies made so far, once they are saved, in place of the files they are of, and none left out.</summary>
    public StoredText Describe(TaskTemplateTask original, IMarkdownText markdownText, CancellationToken cancellationToken) =>
        StoredText.Of(original.Description, markdownText, cancellationToken).WithAttachments(
            _copies.Concat(_pictures.Where(shown => shown.Key.Task == original).Select(shown => KeyValuePair.Create(shown.Key.PictureId, shown.Value))).ToDictionary(file => file.Key, file => file.Value?.Id),
            markdownText, cancellationToken);

    /// <summary>A copy of <paramref name="file" />; null, and left out, when that is not ready.</summary>
    private Attachment? CopyOf(Attachment file)
    {
        if (file.Scan != ScanState.Ready)
        {
            leftOut.Add(file);
            return null;
        }

        Attachment copy = file.Copy();
        (copy.AddedById, copy.AddedAt) = (addedById, addedAt);
        return copy;
    }
}
