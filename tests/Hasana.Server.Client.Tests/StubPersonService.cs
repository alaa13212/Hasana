using Hasana.Application.People;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IPersonService" /> whose people the test sets and whose deactivations it records.</summary>
internal sealed class StubPersonService : IPersonService
{
    public List<ListedPerson> People { get; } = new();

    /// <summary>What deactivating refuses with, or null to deactivate.</summary>
    public Refusal? DeactivateRefusal { get; set; }

    public List<long> Deactivations { get; } = new();

    public Task<IReadOnlyList<ListedPerson>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ListedPerson>>(People.ToList());

    public Task DeactivateAsync(long personId, CancellationToken cancellationToken)
    {
        if (DeactivateRefusal is { } refusal)
            throw new RefusedException(refusal);

        Deactivations.Add(personId);
        int index = People.FindIndex(person => person.Id == personId);
        People[index] = People[index] with { IsDeactivated = true };
        return Task.CompletedTask;
    }
}
