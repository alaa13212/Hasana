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
    private readonly Dictionary<long, string> _files = new();
    private readonly List<string> _milestones = new();

    /// <summary>Leaves out a project that lists the task, only counted when the caller may not read it.</summary>
    public void Add(TemplateTaskProject project)
    {
        if (offer.ReadableProjects.TryGetValue(project.ProjectId, out Project? readable))
            _projects.Add(readable.Name);
        else
            _privateProjectIds.Add(project.ProjectId);
    }

    /// <summary>Leaves out the value of a field, not told when the caller may not read the field or it is of a project among <paramref name="skippedIds" />, left out itself.</summary>
    public void Add(TemplateTaskField value, IReadOnlySet<long> skippedIds)
    {
        if (offer.IsFieldReadable(value.CustomFieldId) && !skippedIds.Contains(value.CustomField.ProjectId))
            _fields.Add(value.CustomField.Name);
    }

    /// <summary>Leaves out a tag, not told when the caller may not read it or a project among <paramref name="skippedIds" />, left out itself, lists it.</summary>
    public void Add(TemplateTaskTag tag, IReadOnlySet<long> skippedIds)
    {
        if (offer.IsTagReadable(tag.TagId) && !offer.IsTagListed(tag.TagId, skippedIds))
            _tags.Add(tag.Tag.Name);
    }

    public void Add(TemplateTaskFollower follower) => _followers.Add(follower.Person.Name);

    public void Add(Attachment file) => _files.TryAdd(file.Id, file.Name);

    /// <summary>Leaves out the Milestone mark of <paramref name="task" />.</summary>
    public void AddMilestone(TaskTemplateTask task) => _milestones.Add(task.Name);

    public TemplateLeftOut ToLeftOut() => new()
    {
        Projects = _projects.ToList(),
        PrivateProjectCount = _privateProjectIds.Count,
        Followers = _followers.ToList(),
        Fields = _fields.ToList(),
        Tags = _tags.ToList(),
        Files = _files.Values.ToList(),
        Milestones = _milestones,
    };
}
