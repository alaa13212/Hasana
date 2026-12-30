using Hasana.Domain.Slack;

namespace Hasana.Infrastructure.Slack;

/// <summary>Reads the stored bot token.</summary>
internal interface ISlackTokens
{
    /// <summary>The bot token of <paramref name="connection" />; when it cannot be read, as after the install's secret key changed, stops everything and answers null.</summary>
    Task<string?> OpenAsync(SlackConnection connection, CancellationToken cancellationToken);
}
