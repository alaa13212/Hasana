using Hasana.Domain.Slack;

namespace Hasana.Application.Slack;

/// <summary>The organisation's connection to Slack, null for none, and the manifest an app is made with, null on an install without an https address.</summary>
public sealed record SlackSettings(ConnectedSlack? Connection, SlackManifest? Manifest)
{
    /// <summary>What is told of <paramref name="connection" />, null for none, without its secrets.</summary>
    public static SlackSettings From(SlackConnection? connection, SlackManifest? manifest) => new(connection is null ? null : ConnectedSlack.From(connection), manifest);

    /// <summary>The settings once no Slack workspace is connected.</summary>
    public SlackSettings Disconnected() => this with { Connection = null };
}
