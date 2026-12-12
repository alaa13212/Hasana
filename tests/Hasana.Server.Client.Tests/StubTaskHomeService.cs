using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ITaskHomeService" /> that records its changes.</summary>
internal sealed class StubTaskHomeService : ITaskHomeService
{
    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<AddHomeForm> Added { get; } = new();

    public List<RemoveHomeForm> Removed { get; } = new();

    public List<MoveTaskForm> Moves { get; } = new();

    public Task AddHomeAsync(AddHomeForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Added.Add(new AddHomeForm { TaskId = form.TaskId, ProjectId = form.ProjectId, SectionId = form.SectionId });
        return Task.CompletedTask;
    }

    public Task RemoveHomeAsync(RemoveHomeForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Removed.Add(new RemoveHomeForm { TaskId = form.TaskId, ProjectId = form.ProjectId });
        return Task.CompletedTask;
    }

    public Task MoveTaskAsync(MoveTaskForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Moves.Add(new MoveTaskForm { TaskId = form.TaskId, ProjectId = form.ProjectId, SectionId = form.SectionId, NeighbourId = form.NeighbourId, IsAfterNeighbour = form.IsAfterNeighbour });
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
