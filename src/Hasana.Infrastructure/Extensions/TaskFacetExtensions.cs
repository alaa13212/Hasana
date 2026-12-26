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

    /// <summary>The Custom fields on the lists of the projects with <paramref name="projectIds" />.</summary>
    public static IQueryable<CustomField> FieldsListedBy(this HasanaDbContext db, IReadOnlyCollection<long> projectIds) =>
        db.CustomFields.Where(field => !field.IsOffList && projectIds.Contains(field.ProjectId));
}
