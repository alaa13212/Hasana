using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Completes and reopens projects within an open change, recording each in the Project activity.</summary>
internal interface IProjectCompletion
{
    /// <summary>Completes <paramref name="project" /> as the caller now; a completed project changes nothing.</summary>
    void Complete(Project project);

    /// <summary>Reopens <paramref name="project" />; an open project changes nothing.</summary>
    void Reopen(Project project);
}
