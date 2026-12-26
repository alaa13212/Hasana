using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Navigation;

internal sealed class PinnedProjects(IProjectService projects) : IPinnedProjects
{
    public event EventHandler? Changed;

    private readonly LateReading _reading = new();

    public IReadOnlyList<ProjectSummary> Items { get; private set; } = [];

    public async Task LoadAsync()
    {
        try
        {
            await _reading.ReadAsync(() => projects.GetActiveProjectsAsync(CancellationToken.None), (read, _) => ShowAsync(read));
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.NoConnection)
        {
        }
    }

    public async Task SetAsync(long projectId, bool isPinned)
    {
        await (isPinned ? projects.PinProjectAsync(projectId, CancellationToken.None) : projects.UnpinProjectAsync(projectId, CancellationToken.None));
        await LoadAsync();
    }

    private Task ShowAsync(IReadOnlyList<ProjectSummary> read)
    {
        Items = read.Where(project => project.IsPinned).ToList();
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }
}
