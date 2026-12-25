namespace Hasana.Infrastructure.Slack;

/// <summary>Asks Slack's Web API; each request ends within seconds, with an answer or with the trouble there was.</summary>
internal interface ISlackClient
{
    /// <summary>Asks whose <paramref name="token" /> is.</summary>
    Task<SlackReply<SlackTokenAnswer>> AskAboutTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>Redeems <paramref name="code" />.</summary>
    Task<SlackReply<SlackSignInTokens>> RedeemAsync(SlackCode code, CancellationToken cancellationToken);

    /// <summary>Sends <paramref name="post" /> as the bot of <paramref name="token" />, to the account itself and with no preview of what it links to.</summary>
    Task<SlackReply<SlackAnswer>> PostAsync(string token, SlackPost post, CancellationToken cancellationToken);
}
