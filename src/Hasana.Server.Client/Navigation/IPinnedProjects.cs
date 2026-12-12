using Hasana.Application.Projects;

namespace Hasana.Server.Client.Navigation;

/// <summary>The projects the person signed in keeps in the side navigation.</summary>
public interface IPinnedProjects
{
    /// <summary>Runs after <see cref="Items" /> changed.</summary>
    event EventHandler? Changed;

    /// <summary>The pinned projects read last, ordered by name.</summary>
    IReadOnlyList<ProjectSummary> Items { get; }

    /// <summary>Reads the pinned projects again.</summary>
    Task LoadAsync();

    /// <summary>Pins the project with <paramref name="projectId" />, or takes it off the side navigation.</summary>
    Task SetAsync(long projectId, bool isPinned);
}
