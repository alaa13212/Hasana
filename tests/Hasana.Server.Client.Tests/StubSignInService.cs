using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ISignInService" /> whose state the test sets and whose calls it records.</summary>
internal sealed class StubSignInService : ISignInService
{
    /// <summary>The first workspace admin of a set-up install.</summary>
    public static readonly SignedInPerson ADMIN = new(1, "هدى الحربي", true);

    public SignInState State { get; set; } = new(true, ADMIN);

    /// <summary>What every sign-in refuses with, or null to let it in.</summary>
    public Refusal? Refusal { get; set; }

    public List<PasswordSignIn> SignIns { get; } = new();

    public int SignOutCount { get; private set; }

    public Task<SignInState> GetStateAsync(CancellationToken cancellationToken) => Task.FromResult(State);

    public Task SignInAsync(PasswordSignIn signIn, CancellationToken cancellationToken)
    {
        SignIns.Add(signIn);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.CompletedTask;
    }

    public Task SignOutAsync(CancellationToken cancellationToken)
    {
        SignOutCount++;
        return Task.CompletedTask;
    }
}
