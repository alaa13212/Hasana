using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain;
using Hasana.Domain.Projects;
using Hasana.Domain.TaskTemplates;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.TaskTemplates;

/// <summary>What the tasks of a Task template can be given, with what they hold already and could not be given again.</summary>
public sealed record TemplateChoices
{
    /// <summary>The template as it was read.</summary>
    public required TaskTemplateDetail Template { get; init; }

    /// <summary>The answers about the task the template makes, then its subtasks.</summary>
    public required IReadOnlyList<TemplateTaskForm> Tasks { get; init; }

    /// <summary>Whom the tasks can go to.</summary>
    public required TemplateAssignees Assignees { get; init; }

    /// <summary>Whether the teams and their people are still being read.</summary>
    public required bool IsReading { get; init; }

    /// <summary>Everyone who can follow a task, by name.</summary>
    public required IReadOnlyList<PersonSummary> People { get; init; }

    /// <summary>The projects the person may add tasks to, by name.</summary>
    public required IReadOnlyList<TemplateProject> Projects { get; init; }

    /// <summary>The custom fields and tags of each project a task of the template is or was in, by its id.</summary>
    public required IReadOnlyDictionary<long, ProjectLists> Lists { get; init; }

    /// <summary>Runs once other projects list one of the tasks.</summary>
    public required EventCallback OnProjectsChanged { get; init; }

    /// <summary>The descriptions saved since the template was read, by the id of their task.</summary>
    public required IReadOnlyDictionary<long, SavedDescription> Described { get; init; }

    /// <summary>Runs with the id of a task and its description once that was saved, and answers the description.</summary>
    public required Func<long, SavedDescription, Task<SavedDescription>> OnDescribed { get; init; }

    /// <summary>What the Expected deliverables of every task are picked from.</summary>
    public required ExpectedDeliverableOptions Expected { get; init; }

    /// <summary>Whether a task may be marked as a Milestone, which only a Delivery project owns.</summary>
    public bool CanHoldMilestones => Template.Project.Kind == ProjectKind.Delivery;

    /// <summary>Where the pictures of the descriptions go.</summary>
    public AttachmentPlace PicturePlace => new() { TaskTemplateId = Template.Id, IsInText = true };

    private IEnumerable<TemplateProject> KnownProjects => Projects.Concat(Template.Tasks.SelectMany(saved => saved.Projects));

    /// <summary>Whether the template holds <paramref name="task" /> already.</summary>
    public bool IsSaved(TemplateTaskForm task) => Template.Tasks.Any(saved => saved.Id == task.Key);

    /// <summary>The latest known description of <paramref name="task" />, which the template holds already.</summary>
    public SavedDescription DescriptionOf(TemplateTaskForm task)
    {
        TemplateTaskView saved = Template.Tasks.First(each => each.Id == task.Key);
        return Described.TryGetValue(task.Key, out SavedDescription? later) && later.Version > saved.DescriptionVersion
            ? later
            : SavedDescription.From(saved);
    }

    /// <summary>The custom fields <paramref name="task" /> can be given a value for, and those it has one for, by project.</summary>
    public IReadOnlyList<TemplateFieldGroup> FieldsFor(TemplateTaskForm task)
    {
        IReadOnlySet<long> projectIds = ProjectsOf(task);
        List<(long ProjectId, IFieldSummary Field)> offered = OrderedLists(projectIds).SelectMany(list => list.Value.Fields.Where(field => field.IsListed).Select(field => (list.Key, (IFieldSummary)field))).ToList();
        HashSet<long> givenIds = task.Fields.Where(field => field.HasValue).Select(field => field.FieldId).ToHashSet();
        IEnumerable<(long ProjectId, IFieldSummary Field)> known = Template.Tasks.SelectMany(saved => saved.Fields).Select(field => (field.ProjectId, (IFieldSummary)field))
            .Concat(Lists.SelectMany(list => list.Value.Fields.Select(field => (list.Key, (IFieldSummary)field))));
        return offered.Concat(known.Where(field => givenIds.Contains(field.Field.Id))).DistinctBy(field => field.Field.Id)
            .GroupBy(field => field.ProjectId, (projectId, fields) => new TemplateFieldGroup(projectId, fields.Select(field => field.Field).ToList())).ToList();
    }

    /// <summary>The tags <paramref name="task" /> can be given and those it has, by name.</summary>
    public IReadOnlyList<INamed> TagsFor(TemplateTaskForm task)
    {
        IEnumerable<INamed> known = Template.Tasks.SelectMany(saved => saved.Tags).Concat(Lists.Values.SelectMany(list => list.Tags));
        return ByName(OrderedLists(ProjectsOf(task)).SelectMany(list => list.Value.Tags), known.Where(tag => task.TagIds.Contains(tag.Id)));
    }

    /// <summary>Everyone who can follow <paramref name="task" /> and those who do, by name.</summary>
    public IReadOnlyList<PersonSummary> FollowersFor(TemplateTaskForm task) =>
        ByName(People, Template.Tasks.SelectMany(saved => saved.Followers).Where(follower => task.FollowerIds.Contains(follower.Id)));

    /// <summary>The projects that <paramref name="task" /> can be listed in besides those it is in with the task above it, and those that list it, by name.</summary>
    public IReadOnlyList<TemplateProject> ProjectsFor(TemplateTaskForm task)
    {
        IReadOnlySet<long> projectIds = ProjectsOf(task);
        return ByName(Projects.Where(project => !projectIds.Contains(project.Id)), KnownProjects.Where(project => task.ProjectIds.Contains(project.Id)));
    }

    /// <summary>What an Expected deliverable of <paramref name="task" /> is picked from, its assignee left out of those who approve.</summary>
    public ExpectedDeliverableOptions ExpectedFor(TemplateTaskForm task) => Expected.Without(task.Assignee);

    /// <summary>How <paramref name="expected" /> shows, picked from what is on offer or held by the template.</summary>
    public ExpectedDeliverableView ViewOf(TemplateExpectedForm expected) =>
        (Template.Tasks.SelectMany(saved => saved.Expected).FirstOrDefault(saved => saved.Id == expected.Id) ?? ExpectedDeliverableView.NEW).Changed(expected, Expected);

    /// <summary>The subtasks <paramref name="task" /> could wait on, in their order; none for the task the template makes.</summary>
    public IReadOnlyList<TemplateTaskForm> BlockersFor(TemplateTaskForm task) => task.Depth == 0 ? [] : Tasks.Skip(1).Where(other => other != task && !other.BlockedBy.Any(link => link.BlockingKey == task.Key)).ToList();

    /// <summary>The name of the project with <paramref name="projectId" />; null for one not known.</summary>
    public string? ProjectNameOf(long projectId) => projectId == Template.Project.Id ? Template.Project.Name : KnownProjects.FirstOrDefault(project => project.Id == projectId)?.Name;

    /// <summary>The row of the task with <paramref name="key" />, from 0 for the task the template makes.</summary>
    public int RowOf(long key) => Tasks.ToList().FindIndex(task => task.Key == key);

    /// <summary>How many projects the person may not read list <paramref name="task" />.</summary>
    public int PrivateProjectCountOf(TemplateTaskForm task) => Template.Tasks.FirstOrDefault(saved => saved.Id == task.Key)?.PrivateProjectCount ?? 0;

    /// <summary>Takes off every task the custom fields and tags of projects it is no longer in.</summary>
    public void DropPartsOfLeftProjects()
    {
        foreach (TemplateTaskForm task in Tasks)
        {
            IReadOnlySet<long> projectIds = ProjectsOf(task);
            List<ProjectLists> joined = OrderedLists(projectIds).Select(list => list.Value).ToList();
            List<ProjectLists> left = Lists.Where(list => !projectIds.Contains(list.Key)).Select(list => list.Value).ToList();
            task.Fields.RemoveAll(field => HasField(left, field.FieldId) && !HasField(joined, field.FieldId));
            task.TagIds.RemoveAll(tagId => HasTag(left, tagId) && !HasTag(joined, tagId));
        }

        static bool HasField(IEnumerable<ProjectLists> lists, long fieldId) => lists.Any(list => list.Fields.Any(field => field.Id == fieldId));

        static bool HasTag(IEnumerable<ProjectLists> lists, long tagId) => lists.Any(list => list.Tags.Any(tag => tag.Id == tagId));
    }

    /// <summary>The ids of the projects <paramref name="task" /> lives in.</summary>
    private IReadOnlySet<long> ProjectsOf(TemplateTaskForm task) =>
        TaskTemplate.ProjectsAlong(Tasks.Select(each => (each.Depth, each.ProjectIds.AsEnumerable())), Template.Project.Id)[Tasks.ToList().IndexOf(task)];

    /// <summary>The lists of the projects with <paramref name="projectIds" />, the template's own project first.</summary>
    private IEnumerable<KeyValuePair<long, ProjectLists>> OrderedLists(IReadOnlySet<long> projectIds) =>
        Lists.Where(list => projectIds.Contains(list.Key)).OrderBy(list => list.Key != Template.Project.Id).ThenBy(list => ProjectNameOf(list.Key), StringComparer.CurrentCulture);

    private static List<TItem> ByName<TItem>(IEnumerable<TItem> offered, IEnumerable<TItem> held) where TItem : INamed =>
        offered.Concat(held).DistinctBy(item => item.Id).OrderBy(item => item.Name, StringComparer.CurrentCulture).ToList();
}
