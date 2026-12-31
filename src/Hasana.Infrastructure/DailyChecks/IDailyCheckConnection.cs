using Hasana.Application.Refusals;
using Hasana.Domain.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>The connection to Slack as the settings of Daily checks use it, refusing with what keeps them from it.</summary>
internal interface IDailyCheckConnection
{
    /// <summary>The connection to Slack; refuses without one, and while Slack refuses it.</summary>
    Task<SlackConnection> GetConnectionAsync(CancellationToken cancellationToken);

    /// <summary>As <see cref="GetConnectionAsync" />, refusing also while Daily checks are off.</summary>
    Task<SlackConnection> GetOnConnectionAsync(CancellationToken cancellationToken);

    /// <summary>The bot token of <paramref name="connection" />; refuses with <see cref="Refusal.SlackNotWorking" /> when it cannot be read.</summary>
    Task<string> OpenTokenAsync(SlackConnection connection, CancellationToken cancellationToken);

    /// <summary>What to refuse with when Slack refused with <paramref name="error" />, null when it gave no answer; stops everything when it refuses the token itself.</summary>
    Task<RefusedException> RefusalOfAsync(SlackConnection connection, string? error, CancellationToken cancellationToken);
}
