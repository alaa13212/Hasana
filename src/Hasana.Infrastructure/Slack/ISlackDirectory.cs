namespace Hasana.Infrastructure.Slack;

/// <summary>Reads the channels of the Slack workspace and who is in them, with the bot token given.</summary>
internal interface ISlackDirectory
{
    /// <summary>The channels Slack shows the app, without the archived.</summary>
    Task<SlackFinding<IReadOnlyList<FoundSlackChannel>>> ReadChannelsAsync(string token, CancellationToken cancellationToken);

    /// <summary>Slack's ids of the members of the channel with <paramref name="channelId" />.</summary>
    Task<SlackFinding<IReadOnlyList<string>>> ReadMembersAsync(string token, string channelId, CancellationToken cancellationToken);

    /// <summary>The people among the accounts with <paramref name="accountIds" />; one Slack does not describe has only an id.</summary>
    Task<SlackFinding<IReadOnlyList<SlackAccount>>> ReadAccountsAsync(string token, IReadOnlySet<string> accountIds, CancellationToken cancellationToken);

    /// <summary>The account with <paramref name="accountId" />, a person's or not; one the app may not see has only an id, and none is found with <see cref="SlackErrors.NO_ACCOUNT" /> when there is no such account.</summary>
    Task<SlackFinding<SlackAccount>> ReadAccountAsync(string token, string accountId, CancellationToken cancellationToken);

    /// <summary>The people among the members of the channel with <paramref name="channelId" />; a member Slack does not describe has only an id.</summary>
    Task<SlackFinding<IReadOnlyList<SlackAccount>>> ReadPeopleAsync(string token, string channelId, CancellationToken cancellationToken);
}
