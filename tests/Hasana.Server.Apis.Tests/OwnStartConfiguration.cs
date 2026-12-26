using System.Runtime.CompilerServices;
using Hasana.Infrastructure.SignIn;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Server.Apis.Tests;

/// <summary>Keeps for each test what the server read of the sign-in provider the test meets, which <paramref name="world" /> gives.</summary>
internal sealed class OwnStartConfiguration(Func<OutsideWorld> world, IProviderClient client, TimeProvider clock) : IStartConfiguration
{
    private readonly ConditionalWeakTable<OutsideWorld, StartConfiguration> _kept = new();

    private StartConfiguration Own => _kept.GetValue(world(), _ => new StartConfiguration(client, clock));

    public Task<OpenIdConnectConfiguration> ReadAsync(string issuer, CancellationToken cancellationToken) => Own.ReadAsync(issuer, cancellationToken);

    public void Forget() => Own.Forget();
}
