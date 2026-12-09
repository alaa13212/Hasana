using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IPasswordResetService" /> that records its calls and refuses resets when the test says so.</summary>
internal sealed class StubPasswordResetService : IPasswordResetService
{
    /// <summary>What every reset refuses with, or null to accept it.</summary>
    public Refusal? ResetRefusal { get; set; }

    public List<string> Requests { get; } = new();

    public List<PasswordResetForm> Resets { get; } = new();

    public Task RequestAsync(PasswordResetRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request.Email);
        return Task.CompletedTask;
    }

    public Task ResetAsync(PasswordResetForm form, CancellationToken cancellationToken)
    {
        Resets.Add(form);
        return ResetRefusal is { } refusal ? throw new RefusedException(refusal) : Task.CompletedTask;
    }
}
