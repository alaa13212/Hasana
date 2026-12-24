namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>The ids of the projects a task made from a task of a Task template lives in, and of those left out that list it or a task above it.</summary>
internal readonly record struct TemplateTaskHomes(IReadOnlySet<long> UsedIds, IReadOnlySet<long> SkippedIds)
{
    /// <summary><paramref name="projectIds" /> parted by whether they are among <paramref name="usableIds" />.</summary>
    public static TemplateTaskHomes Of(IReadOnlySet<long> projectIds, IReadOnlySet<long> usableIds) =>
        new(projectIds.Where(usableIds.Contains).ToHashSet(), projectIds.Where(id => !usableIds.Contains(id)).ToHashSet());
}
