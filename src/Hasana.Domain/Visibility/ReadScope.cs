using System.Linq.Expressions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Visibility;

/// <summary>Everything one person may read, as the one definition that every project and task query and check shares.</summary>
public sealed class ReadScope
{
    private readonly Func<Project, bool> _canReadProject;
    private readonly Func<TaskItem, bool> _canReadTask;

    /// <summary>The projects the person may read, for a database query.</summary>
    public Expression<Func<Project, bool>> Projects { get; }

    /// <summary>The tasks the person may read, through the project they sit in, for a database query.</summary>
    public Expression<Func<TaskItem, bool>> Tasks { get; }

    /// <summary>Creates the scope of someone who works on the projects of <paramref name="workedTeamIds" />.</summary>
    public ReadScope(IReadOnlyCollection<long> workedTeamIds)
    {
        Projects = project => project.Visibility == ProjectVisibility.Workspace || workedTeamIds.Contains(project.TeamId);
        Tasks = task => task.Project.Visibility == ProjectVisibility.Workspace || workedTeamIds.Contains(task.Project.TeamId);
        _canReadProject = Projects.Compile();
        _canReadTask = Tasks.Compile();
    }

    /// <summary>Whether the person may read <paramref name="project" />.</summary>
    public bool CanRead(Project project) => _canReadProject(project);

    /// <summary>Whether the person may read <paramref name="task" />, whose project is loaded.</summary>
    public bool CanRead(TaskItem task) => _canReadTask(task);
}
