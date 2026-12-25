using Hasana.Domain.Slack;

namespace Hasana.Infrastructure.Slack;

/// <summary>A Slack link messages go through, and the connection it belongs to.</summary>
internal sealed record OpenSlackLink(SlackLink Link, SlackConnection Connection);
