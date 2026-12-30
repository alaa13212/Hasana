namespace Hasana.Infrastructure.Slack;

/// <summary>Reads the channels of the Slack workspace, who is in them and who posted there, with the bot token given.</summary>
internal interface ISlackDirectory
{
    /// <summary>The channels Slack shows the app, without the archived.</summary>
    Task<SlackFinding<IReadOnlyList<FoundSlackChannel>>> ReadChannelsAsync(string token, CancellationToken cancellationToken);

    /// <summary>The people among the members of the channel with <paramref name="channelId" />; a member Slack does not describe has only an id.</summary>
    Task<SlackFinding<IReadOnlyList<SlackAccount>>> ReadPeopleAsync(string token, string channelId, CancellationToken cancellationToken);

    /// <summary>Slack's ids of the accounts that posted a message from <paramref name="channel" />'s moment on, replies in threads, Slack's own lines and messages of bots and apps left out.</summary>
    Task<SlackFinding<IReadOnlySet<string>>> ReadPostersAsync(string token, SlackChannelSince channel, CancellationToken cancellationToken);
}
