using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ISignInProviderService" /> whose settings the test sets and whose calls it records.</summary>
internal sealed class StubSignInProviderService : ISignInProviderService
{
    public SignInProviderSettings Settings { get; set; } = new(null, true, false);

    /// <summary>What every call refuses with, or null to answer it.</summary>
    public Refusal? Refusal { get; set; }

    /// <summary>Copies of the forms sent, as they were when sent.</summary>
    public List<SignInProviderForm> Connections { get; } = new();

    public List<PasswordSignInSwitch> Switches { get; } = new();

    public Task<SignInProviderSettings> GetSettingsAsync(CancellationToken cancellationToken) => Answer();

    public Task<SignInProviderSettings> ConnectAsync(SignInProviderForm form, CancellationToken cancellationToken)
    {
        Connections.Add(new SignInProviderForm
        {
            Issuer = form.Issuer,
            ClientId = form.ClientId,
            ClientSecret = form.ClientSecret,
            AllowedDomains = form.AllowedDomains,
        });
        return Answer();
    }

    public Task<SignInProviderSettings> SwitchPasswordSignInAsync(PasswordSignInSwitch change, CancellationToken cancellationToken)
    {
        Switches.Add(change);
        return Answer();
    }

    private Task<SignInProviderSettings> Answer() => Refusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult(Settings);
}
