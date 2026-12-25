using System.Linq.Expressions;
using Hasana.Domain.Projects;

namespace Hasana.Application.Tasks;

/// <summary>A project that lists a tag, or that a new one goes to.</summary>
public sealed record TagProject(long Id, string Name)
{
    /// <summary>A project, as the database reads it.</summary>
    public static readonly Expression<Func<Project, TagProject>> FROM_PROJECT = project => new TagProject(project.Id, project.Name);

    /// <summary>The project of <paramref name="home" />.</summary>
    public static TagProject From(TaskHomeView home) => new(home.ProjectId, home.ProjectName);
}
