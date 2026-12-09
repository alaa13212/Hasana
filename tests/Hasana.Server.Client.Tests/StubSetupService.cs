using Hasana.Application.Refusals;
using Hasana.Application.Setup;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ISetupService" /> that records the forms it receives.</summary>
internal sealed class StubSetupService : ISetupService
{
    /// <summary>What every setup refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<SetupForm> Forms { get; } = new();

    public Task SetUpAsync(SetupForm form, CancellationToken cancellationToken)
    {
        Forms.Add(form);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.CompletedTask;
    }
}
