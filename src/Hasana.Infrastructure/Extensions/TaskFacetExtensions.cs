using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Which projects show a reader the Custom fields and Tags of a task.</summary>
internal static class TaskFacetExtensions
{
    /// <summary>The ids of the projects the task with <paramref name="taskId" /> lives in, by its own home or one of a task above it, that the reader with <paramref name="scope" /> may read.</summary>
    public static IQueryable<long> ReadableHomeIdsOf(this HasanaDbContext db, ReadScope scope, long taskId)
    {
        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return db.HomesOf(taskId).Select(home => home.ProjectId).Where(projectId => readable.Contains(projectId));
    }

    /// <summary>The Tags that tasks show through <paramref name="homes" />: those listed by a project that one of the homes puts the task, or a task above it, in.</summary>
    public static IQueryable<TaskTag> TagsShownThrough(this HasanaDbContext db, IQueryable<TaskHome> homes) =>
        db.TaskTags.Where(tagged =>
            homes.Any(home => home.TaskId == tagged.TaskId && db.ProjectTags.Any(listed => listed.ProjectId == home.ProjectId && listed.TagId == tagged.TagId))
            || db.TaskAncestors.Any(above => above.TaskId == tagged.TaskId
                                             && homes.Any(home => home.TaskId == above.AncestorId && db.ProjectTags.Any(listed => listed.ProjectId == home.ProjectId && listed.TagId == tagged.TagId))));

    /// <summary>The Custom fields on the lists of the projects with <paramref name="projectIds" />.</summary>
    public static IQueryable<CustomField> FieldsListedBy(this HasanaDbContext db, IReadOnlyCollection<long> projectIds) =>
        db.CustomFields.Where(field => !field.IsOffList && projectIds.Contains(field.ProjectId));

    /// <summary>The fields on the list of the project with <paramref name="projectId" /> that its tasks can be grouped by.</summary>
    public static IQueryable<CustomField> GroupFieldsListedBy(this HasanaDbContext db, long projectId) =>
        db.FieldsListedBy([projectId]).Where(field => CustomFieldKindExtensions.GROUPED_KINDS.Contains(field.Kind));
}
