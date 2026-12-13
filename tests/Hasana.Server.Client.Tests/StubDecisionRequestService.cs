using Hasana.Application.Decisions;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IDecisionRequestService" /> that records what it is asked.</summary>
internal sealed class StubDecisionRequestService : IDecisionRequestService
{
    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<DecisionRequestForm> Asked { get; } = new();

    public List<DecisionRequestForm> Changes { get; } = new();

    public List<DecideForm> Decisions { get; } = new();

    public List<WithdrawDecisionRequestForm> Withdrawals { get; } = new();

    public Task AskAsync(DecisionRequestForm form, CancellationToken cancellationToken) => Record(Asked, form);

    public Task ChangeAsync(DecisionRequestForm form, CancellationToken cancellationToken) => Record(Changes, form);

    public Task DecideAsync(DecideForm form, CancellationToken cancellationToken) => Record(Decisions, form);

    public Task WithdrawAsync(WithdrawDecisionRequestForm form, CancellationToken cancellationToken) => Record(Withdrawals, form);

    private Task Record<T>(List<T> sent, T form)
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);

        sent.Add(form);
        return Task.CompletedTask;
    }
}
