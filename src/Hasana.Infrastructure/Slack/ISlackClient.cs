namespace Hasana.Infrastructure.Slack;

/// <summary>Asks Slack's Web API; each request ends within seconds, with an answer or with the trouble there was.</summary>
internal interface ISlackClient
{
    /// <summary>Asks whose <paramref name="token" /> is.</summary>
    Task<SlackReply<SlackTokenAnswer>> AskAboutTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>Redeems <paramref name="code" />.</summary>
    Task<SlackReply<SlackSignInTokens>> RedeemAsync(SlackCode code, CancellationToken cancellationToken);

    /// <summary>Asks for a page of the public channels and of the private ones the app was invited to, without the archived.</summary>
    Task<SlackReply<SlackChannelsAnswer>> ReadChannelsAsync(string token, SlackPage page, CancellationToken cancellationToken);

    /// <summary>Asks for the channel with <paramref name="channelId" />.</summary>
    Task<SlackReply<SlackChannelAnswer>> ReadChannelAsync(string token, string channelId, CancellationToken cancellationToken);

    /// <summary>Asks for a page of the members of a channel.</summary>
    Task<SlackReply<SlackMembersAnswer>> ReadMembersAsync(string token, SlackPage page, CancellationToken cancellationToken);

    /// <summary>Asks for a page of the messages of a channel, newest first, without the replies in threads that are not shown in the channel too.</summary>
    Task<SlackReply<SlackMessagesAnswer>> ReadMessagesAsync(string token, SlackPage page, CancellationToken cancellationToken);

    /// <summary>Asks for a page of the accounts of the Slack workspace.</summary>
    Task<SlackReply<SlackAccountsAnswer>> ReadAccountsAsync(string token, SlackPage page, CancellationToken cancellationToken);

    /// <summary>Asks for the account with <paramref name="accountId" />, which may be of another Slack workspace that shares a channel.</summary>
    Task<SlackReply<SlackAccountAnswer>> ReadAccountAsync(string token, string accountId, CancellationToken cancellationToken);

    /// <summary>Sends <paramref name="post" /> as the bot of <paramref name="token" />, with no preview of what it links to.</summary>
    Task<SlackReply<SlackAnswer>> PostAsync(string token, SlackPost post, CancellationToken cancellationToken);
}
