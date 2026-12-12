using Hasana.Application.Decisions;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IDecisionService" /> that records what it is asked.</summary>
internal sealed class StubDecisionService : IDecisionService
{
    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<DecisionForm> Asked { get; } = new();

    public List<DecisionForm> Changes { get; } = new();

    public List<DecideForm> Decisions { get; } = new();

    public List<WithdrawDecisionForm> Withdrawals { get; } = new();

    public Task AskAsync(DecisionForm form, CancellationToken cancellationToken) => Record(Asked, form);

    public Task ChangeAsync(DecisionForm form, CancellationToken cancellationToken) => Record(Changes, form);

    public Task DecideAsync(DecideForm form, CancellationToken cancellationToken) => Record(Decisions, form);

    public Task WithdrawAsync(WithdrawDecisionForm form, CancellationToken cancellationToken) => Record(Withdrawals, form);

    private Task Record<T>(List<T> sent, T form)
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);

        sent.Add(form);
        return Task.CompletedTask;
    }
}
