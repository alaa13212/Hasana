using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Navigation;

internal sealed class PinnedProjects(IProjectService projects) : IPinnedProjects
{
    public event EventHandler? Changed;

    private readonly LateReading _reading = new();

    /// <summary>Every active project as last read, with the pins the person changed since.</summary>
    private IReadOnlyList<ProjectSummary> _active = [];

    public IReadOnlyList<ProjectSummary> Items => _active.Where(project => project.IsPinned).ToList();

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
        await ShowPinAsync(projectId, isPinned);
        try
        {
            await (isPinned ? projects.PinProjectAsync(projectId, CancellationToken.None) : projects.UnpinProjectAsync(projectId, CancellationToken.None));
        }
        catch
        {
            await ShowPinAsync(projectId, !isPinned);
            throw;
        }

        await LoadAsync();
    }

    private Task ShowPinAsync(long projectId, bool isPinned) => ShowAsync(_active.Select(project => project.Id == projectId ? project.Pinned(isPinned) : project).ToList());

    private Task ShowAsync(IReadOnlyList<ProjectSummary> read)
    {
        _active = read;
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }
}
