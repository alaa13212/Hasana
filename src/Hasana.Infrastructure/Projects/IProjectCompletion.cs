using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Completes and reopens projects within an open change, recording each in the Project activity.</summary>
internal interface IProjectCompletion
{
    /// <summary>Completes <paramref name="project" /> as the caller now, or reopens it, as <paramref name="isCompleted" /> says; a project already so changes nothing.</summary>
    void Set(Project project, bool isCompleted);
}
