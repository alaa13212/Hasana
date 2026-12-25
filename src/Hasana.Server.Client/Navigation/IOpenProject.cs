using Hasana.Application.Projects;

namespace Hasana.Server.Client.Navigation;

/// <summary>A project whose page is open.</summary>
public interface IOpenProject
{
    /// <summary>The project as the page shows it; null until it is read and while it is out of the person's sight.</summary>
    ProjectDetail? Detail { get; }

    /// <summary>The tabs of the page, in order.</summary>
    IReadOnlyList<ProjectTab> Tabs { get; }

    /// <summary>Pins the project to the side navigation, or takes it off, and shows it on the page.</summary>
    Task PinAsync(bool isPinned);
}
