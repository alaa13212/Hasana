using Hasana.Application.Projects;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Navigation;

internal sealed class PinnedProjects(IProjectService projects) : IPinnedProjects
{
    public event EventHandler? Changed;

    public IReadOnlyList<ProjectSummary> Items { get; private set; } = [];

    public async Task LoadAsync()
    {
        try
        {
            Items = (await projects.GetActiveProjectsAsync(CancellationToken.None)).Where(project => project.IsPinned).ToList();
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.NoConnection)
        {
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task SetAsync(long projectId, bool isPinned)
    {
        await (isPinned ? projects.PinProjectAsync(projectId, CancellationToken.None) : projects.UnpinProjectAsync(projectId, CancellationToken.None));
        await LoadAsync();
    }
}
