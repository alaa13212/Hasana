using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IAuthenticatorCodeService" /> whose answers the test sets and whose calls it records.</summary>
internal sealed class StubAuthenticatorCodeService : IAuthenticatorCodeService
{
    public static readonly AuthenticatorSetup SETUP = new("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", "otpauth://totp/Al-Noor:omar%40alnoor.example?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");

    public AuthenticatorCodeStatus Status { get; set; } = new(true, false, false);

    /// <summary>What adding and removing refuse with, or null to let them through.</summary>
    public Refusal? Refusal { get; set; }

    public List<AddAuthenticatorCodeForm> Adds { get; } = new();

    public List<string> Removes { get; } = new();

    public Task<AuthenticatorCodeStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(Status);

    public Task<AuthenticatorSetup> StartSetupAsync(CancellationToken cancellationToken) => Task.FromResult(SETUP);

    public Task AddAsync(AddAuthenticatorCodeForm form, CancellationToken cancellationToken)
    {
        Adds.Add(new AddAuthenticatorCodeForm { Secret = form.Secret, Code = form.Code });
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.CompletedTask;
    }

    public Task RemoveAsync(RemoveAuthenticatorCodeForm form, CancellationToken cancellationToken)
    {
        Removes.Add(form.Code);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.CompletedTask;
    }
}
