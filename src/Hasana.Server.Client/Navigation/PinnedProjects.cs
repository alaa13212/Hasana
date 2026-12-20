using Hasana.Application.Projects;

namespace Hasana.Server.Client.Navigation;

internal sealed class PinnedProjects(IProjectService projects) : IPinnedProjects
{
    public event EventHandler? Changed;

    public IReadOnlyList<ProjectSummary> Items { get; private set; } = [];

    public async Task LoadAsync()
    {
        Items = (await projects.GetProjectsAsync(CancellationToken.None)).Where(project => project.IsPinned && !project.IsArchived).ToList();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task SetAsync(long projectId, bool isPinned)
    {
        await (isPinned ? projects.PinProjectAsync(projectId, CancellationToken.None) : projects.UnpinProjectAsync(projectId, CancellationToken.None));
        await LoadAsync();
    }
}
