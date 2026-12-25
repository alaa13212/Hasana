using Hasana.Domain.Slack;

namespace Hasana.Application.Slack;

/// <summary>What a person's Slack link is read from: the connection, their link, null for none, and what keeps messages from everyone, null for nothing.</summary>
public readonly record struct SlackLinkReadout(SlackConnection Connection, SlackLink? Link, SlackObstacle? Obstacle);
