using Hasana.Domain;

namespace Hasana.Application.TaskTemplates;

/// <summary>A project besides the template's own that lists a task of a Task template.</summary>
public sealed record TemplateProject(long Id, string Name) : INamed
{
    /// <summary><paramref name="project" /> as a Task template lists it.</summary>
    public static TemplateProject From(INamed project) => new(project.Id, project.Name);
}
