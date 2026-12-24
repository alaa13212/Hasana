using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Projects;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Gathers what is left out while a Task template is used or copied, each item once.</summary>
internal sealed class LeftOutParts(TemplateOffer offer)
{
    private readonly HashSet<string> _projects = new();
    private readonly HashSet<long> _privateProjectIds = new();
    private readonly HashSet<string> _followers = new();
    private readonly HashSet<string> _fields = new();
    private readonly HashSet<string> _tags = new();
    private readonly List<string> _files = new();
    private readonly List<string> _milestones = new();

    /// <summary>Leaves out a project that lists the task, only counted when the caller may not read it.</summary>
    public void Add(TemplateTaskProject project)
    {
        if (offer.ReadableProjects.TryGetValue(project.ProjectId, out Project? readable))
            _projects.Add(readable.Name);
        else
            _privateProjectIds.Add(project.ProjectId);
    }

    /// <summary>Leaves out the value of a field, not told when the caller may not read the field.</summary>
    public void Add(TemplateTaskField value)
    {
        if (offer.IsFieldReadable(value.CustomFieldId))
            _fields.Add(value.CustomField.Name);
    }

    /// <summary>Leaves out a tag, not told when the caller may not read it.</summary>
    public void Add(TemplateTaskTag tag)
    {
        if (offer.IsTagReadable(tag.TagId))
            _tags.Add(tag.Tag.Name);
    }

    /// <summary>As <see cref="Add(TemplateTaskField)" />, not told when the field is of a project among <paramref name="skippedIds" />, left out itself.</summary>
    public void AddUnlessOf(IReadOnlySet<long> skippedIds, TemplateTaskField value)
    {
        if (!skippedIds.Contains(value.CustomField.ProjectId))
            Add(value);
    }

    /// <summary>As <see cref="Add(TemplateTaskTag)" />, not told when a project among <paramref name="skippedIds" />, left out itself, lists the tag.</summary>
    public void AddUnlessOf(IReadOnlySet<long> skippedIds, TemplateTaskTag tag)
    {
        if (!offer.IsTagListed(tag.TagId, skippedIds))
            Add(tag);
    }

    public void Add(TemplateTaskFollower follower) => _followers.Add(follower.Person.Name);

    public void Add(Attachment file) => _files.Add(file.Name);

    /// <summary>Leaves out the Milestone mark of <paramref name="task" />.</summary>
    public void AddMilestone(TaskTemplateTask task) => _milestones.Add(task.Name);

    public TemplateLeftOut ToLeftOut() => new()
    {
        Projects = _projects.ToList(),
        PrivateProjectCount = _privateProjectIds.Count,
        Followers = _followers.ToList(),
        Fields = _fields.ToList(),
        Tags = _tags.ToList(),
        Files = _files,
        Milestones = _milestones,
    };
}
