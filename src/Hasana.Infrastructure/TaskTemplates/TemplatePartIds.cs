using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>The ids of the projects, custom fields, tags and people that the tasks of a Task template name.</summary>
internal sealed record TemplatePartIds(IReadOnlyCollection<long> ProjectIds, IReadOnlyCollection<long> FieldIds, IReadOnlyCollection<long> TagIds, IReadOnlyCollection<long> PersonIds)
{
    /// <summary>Those <paramref name="tasks" /> hold, whose parts are loaded.</summary>
    public static TemplatePartIds Of(IReadOnlyCollection<TaskTemplateTask> tasks) => new(
        tasks.SelectMany(task => task.Projects).Select(project => project.ProjectId).ToHashSet(),
        tasks.SelectMany(task => task.Fields).Select(field => field.CustomFieldId).ToHashSet(),
        tasks.SelectMany(task => task.Tags).Select(tag => tag.TagId).ToHashSet(),
        tasks.SelectMany(task => task.Followers).Select(follower => follower.PersonId).ToHashSet());

    /// <summary>These ids and those of <paramref name="other" />.</summary>
    public TemplatePartIds And(TemplatePartIds other) =>
        new(ProjectIds.Union(other.ProjectIds).ToList(), FieldIds.Union(other.FieldIds).ToList(), TagIds.Union(other.TagIds).ToList(), PersonIds.Union(other.PersonIds).ToList());
}
