using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ISubtaskSectionService" /> that records its changes.</summary>
internal sealed class StubSubtaskSectionService : ISubtaskSectionService
{
    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<NewSubtaskSectionForm> Added { get; } = new();

    public List<RenameSectionForm> Renames { get; } = new();

    public List<MoveSectionForm> Moves { get; } = new();

    public List<RemoveSectionForm> Removals { get; } = new();

    public Task<long> AddSectionAsync(NewSubtaskSectionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Added.Add(new NewSubtaskSectionForm { TaskId = form.TaskId, Name = form.Name });
        return Task.FromResult(500L + Added.Count);
    }

    public Task RenameSectionAsync(RenameSectionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Renames.Add(new RenameSectionForm { OwnerId = form.OwnerId, SectionId = form.SectionId, Name = form.Name });
        return Task.CompletedTask;
    }

    public Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Moves.Add(form);
        return Task.CompletedTask;
    }

    public Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Removals.Add(form);
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
