using Hasana.Application.Tasks;

namespace Hasana.Application.Projects;

/// <summary>A project a person may pick to put something on.</summary>
public sealed record ProjectChoice(long Id, string Name)
{
    /// <summary>The choice of the project <paramref name="home" /> is in.</summary>
    public static ProjectChoice From(TaskHomeView home) => new(home.ProjectId, home.ProjectName);
}
