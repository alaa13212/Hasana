using Hasana.Application.Agents;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IAgentConsentService" /> whose request the test sets and whose answers it records.</summary>
internal sealed class StubAgentConsentService : IAgentConsentService
{
    public ConsentView View { get; set; } = new("Desk helper", null, "http://127.0.0.1:5000/callback", true, "Al-Noor Studio", "هدى الحربي");

    /// <summary>What describing the request refuses with, or null to describe it.</summary>
    public Refusal? Refusal { get; set; }

    public List<AuthorizationQuery> Described { get; } = new();

    public List<ApproveAgentForm> Approved { get; } = new();

    public List<AuthorizationQuery> Denied { get; } = new();

    public Task<ConsentView> DescribeAsync(AuthorizationQuery request, CancellationToken cancellationToken)
    {
        Described.Add(request);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult(View);
    }

    public Task<string> ApproveAsync(ApproveAgentForm form, CancellationToken cancellationToken)
    {
        Approved.Add(form);
        return Task.FromResult(View.ReturnAddress + "?code=the-code");
    }

    public Task<string> DenyAsync(AuthorizationQuery request, CancellationToken cancellationToken)
    {
        Denied.Add(request);
        return Task.FromResult(View.ReturnAddress + "?error=access_denied");
    }
}
