using System.Linq.Expressions;
using Hasana.Application.Tasks;
using Hasana.Domain;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project a person may pick to put something on.</summary>
public sealed record ProjectChoice(long Id, string Name)
{
    /// <summary>The choice of a project, as the database reads it.</summary>
    public static readonly Expression<Func<Project, ProjectChoice>> FROM_PROJECT = project => new ProjectChoice(project.Id, project.Name);

    /// <summary>The choice of <paramref name="project" />.</summary>
    public static ProjectChoice From(INamed project) => new(project.Id, project.Name);

    /// <summary>The choice of the project <paramref name="home" /> is in.</summary>
    public static ProjectChoice From(TaskHomeView home) => new(home.ProjectId, home.ProjectName);
}
