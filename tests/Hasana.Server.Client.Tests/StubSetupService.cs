using Hasana.Application.Refusals;
using Hasana.Application.Setup;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ISetupService" /> that records the forms it receives.</summary>
internal sealed class StubSetupService : ISetupService
{
    /// <summary>What every setup refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<SetupForm> Forms { get; } = new();

    /// <summary>What every accepted setup answers.</summary>
    public SetupOutcome Outcome { get; set; } = new(false);

    public Task<SetupOutcome> SetUpAsync(SetupForm form, CancellationToken cancellationToken)
    {
        Forms.Add(form);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult(Outcome);
    }
}
