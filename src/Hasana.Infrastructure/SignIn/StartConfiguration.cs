using Hasana.Application.Refusals;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.SignIn;

internal sealed class StartConfiguration(IProviderClient client, TimeProvider clock) : IStartConfiguration
{
    /// <summary>How long a configuration is shared after it was read.</summary>
    public static readonly TimeSpan KEPT_FOR = TimeSpan.FromMinutes(1);

    /// <summary>How long a failed read is remembered.</summary>
    public static readonly TimeSpan FAILURE_KEPT_FOR = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private string? _issuer;
    private Task<Answer>? _read;

    public async Task<OpenIdConnectConfiguration> ReadAsync(string issuer, CancellationToken cancellationToken)
    {
        Answer answer = await JoinRead(issuer).WaitAsync(cancellationToken);
        return answer.Configuration ?? throw new RefusedException(Refusal.ProviderUnreachable);
    }

    public void Forget()
    {
        lock (_lock)
            _read = null;
    }

    /// <summary>The read of <paramref name="issuer" />'s configuration under way or made lately, else a new one.</summary>
    private Task<Answer> JoinRead(string issuer)
    {
        lock (_lock)
        {
            if (_read is { } read && _issuer == issuer && (!read.IsCompleted || (read.IsCompletedSuccessfully && clock.GetUtcNow() < read.Result.KeptUntil)))
                return read;

            _issuer = issuer;
            return _read = AskAsync(issuer);
        }
    }

    private async Task<Answer> AskAsync(string issuer)
    {
        try
        {
            OpenIdConnectConfiguration configuration = await client.DiscoverAsync(issuer, CancellationToken.None);
            return new Answer(configuration, clock.GetUtcNow() + KEPT_FOR);
        }
        catch (RefusedException)
        {
            return new Answer(null, clock.GetUtcNow() + FAILURE_KEPT_FOR);
        }
    }

    /// <summary>What came of one read: the configuration, or null when it failed.</summary>
    private sealed record Answer(OpenIdConnectConfiguration? Configuration, DateTimeOffset KeptUntil);
}
