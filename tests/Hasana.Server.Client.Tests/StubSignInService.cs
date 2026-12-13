using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ISignInService" /> whose state the test sets and whose calls it records.</summary>
internal sealed class StubSignInService : ISignInService
{
    /// <summary>The first workspace admin of a set-up install.</summary>
    public static readonly SignedInPerson ADMIN = new(1, "هدى الحربي", true);

    public SignInState State { get; set; } = new(true, ADMIN, false);

    /// <summary>A state still on its way, answered instead of <see cref="State" /> when set.</summary>
    public Task<SignInState>? PendingState { get; set; }

    /// <summary>What every sign-in of any kind refuses with, or null to let it in.</summary>
    public Refusal? Refusal { get; set; }

    public List<PasswordSignIn> SignIns { get; } = new();

    /// <summary>The address every provider sign-in sends the browser to.</summary>
    public string ProviderAddress { get; set; } = "https://login.alnoor.example/authorize?state=abc";

    public List<ProviderSignInStart> ProviderStarts { get; } = new();

    public List<ProviderSignInFinish> ProviderFinishes { get; } = new();

    /// <summary>Where a finished provider sign-in sends an agent's client back to; null for a sign-in that approved none.</summary>
    public string? AgentReturnAddress { get; set; }

    public List<OpenedAdminSignInLink> OpenedAdminSignInLinks { get; } = new();

    public int SignOutCount { get; private set; }

    public Task<SignInState> GetStateAsync(CancellationToken cancellationToken) => PendingState ?? Task.FromResult(State);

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

    public Task<string> StartProviderSignInAsync(ProviderSignInStart start, CancellationToken cancellationToken)
    {
        ProviderStarts.Add(start);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult(ProviderAddress);
    }

    public Task<FinishedProviderSignIn> FinishProviderSignInAsync(ProviderSignInFinish finish, CancellationToken cancellationToken)
    {
        ProviderFinishes.Add(finish);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult(new FinishedProviderSignIn(AgentReturnAddress));
    }

    public Task SignInWithAdminSignInLinkAsync(OpenedAdminSignInLink link, CancellationToken cancellationToken)
    {
        OpenedAdminSignInLinks.Add(link);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.CompletedTask;
    }
}
