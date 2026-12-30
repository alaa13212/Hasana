using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Slack;

internal sealed class SlackDirectory(ISlackClient client, ILogger<SlackDirectory> logger) : ISlackDirectory
{
    public Task<SlackFinding<IReadOnlyList<FoundSlackChannel>>> ReadChannelsAsync(string token, CancellationToken cancellationToken) =>
        ReadAllAsync<SlackChannelsAnswer, FoundSlackChannel>(cursor => client.ReadChannelsAsync(token, new SlackPage(cursor), cancellationToken));

    public async Task<SlackFinding<IReadOnlyList<SlackAccount>>> ReadPeopleAsync(string token, string channelId, CancellationToken cancellationToken)
    {
        SlackFinding<IReadOnlyList<string>> members = await ReadAllAsync<SlackMembersAnswer, string>(cursor => client.ReadMembersAsync(token, new SlackPage(cursor, channelId), cancellationToken));
        if (members.Found is not { } memberIds)
            return new SlackFinding<IReadOnlyList<SlackAccount>>(null, members.Error, members.Trouble);

        HashSet<string> missing = memberIds.ToHashSet();
        List<SlackAccount> accounts = [];
        SlackReply<SlackAccountsAnswer>? failed = await ReadPagesAsync<SlackAccountsAnswer, SlackAccount>(cursor => client.ReadAccountsAsync(token, new SlackPage(cursor), cancellationToken), page =>
        {
            accounts.AddRange(page.Where(account => missing.Remove(account.Id)));
            return missing.Count > 0;
        });
        if (failed is not null)
            return SlackFinding<IReadOnlyList<SlackAccount>>.Without(failed);

        foreach (string accountId in missing)
        {
            SlackReply<SlackAccountAnswer> reply = await client.ReadAccountAsync(token, accountId, cancellationToken);
            if (reply.Answer is { IsOk: true, Account: { } account })
                accounts.Add(account);
            else if (reply.Answer?.Error is { } error && SlackErrors.OF_PERSON.Contains(error))
            {
                accounts.Add(new SlackAccount { Id = accountId });
                logger.LogWarning("Slack does not say who SlackUserId={SlackUserId} in ChannelId={ChannelId} is. Error={Error}", accountId, channelId, error);
            }
            else
                return SlackFinding<IReadOnlyList<SlackAccount>>.Without(reply);
        }

        return new SlackFinding<IReadOnlyList<SlackAccount>>(accounts.Where(account => account.IsPersons).ToList());
    }

    public async Task<SlackFinding<IReadOnlySet<string>>> ReadPostersAsync(string token, SlackChannelSince channel, CancellationToken cancellationToken)
    {
        HashSet<string> posters = [];
        SlackReply<SlackMessagesAnswer>? failed = await ReadPagesAsync<SlackMessagesAnswer, SlackChannelMessage>(cursor => client.ReadMessagesAsync(token, new SlackPage(cursor, channel.ChannelId, channel.Since), cancellationToken), page =>
        {
            posters.UnionWith(page.Where(message => message.IsUpdate).Select(message => message.AccountId!));
            return true;
        });
        return failed is null ? new SlackFinding<IReadOnlySet<string>>(posters) : SlackFinding<IReadOnlySet<string>>.Without(failed);
    }

    /// <summary>What every page lists that <paramref name="ask" /> gets for the cursor of each.</summary>
    private static async Task<SlackFinding<IReadOnlyList<TItem>>> ReadAllAsync<TAnswer, TItem>(Func<string?, Task<SlackReply<TAnswer>>> ask)
        where TAnswer : SlackPageAnswerBase<TItem>
    {
        List<TItem> items = [];
        SlackReply<TAnswer>? failed = await ReadPagesAsync<TAnswer, TItem>(ask, page =>
        {
            items.AddRange(page);
            return true;
        });
        return failed is null ? new SlackFinding<IReadOnlyList<TItem>>(items) : SlackFinding<IReadOnlyList<TItem>>.Without(failed);
    }

    /// <summary>Hands <paramref name="take" /> what each page lists that <paramref name="ask" /> gets for the cursor of each, while it asks for more; the reply that brought no page, null when all did.</summary>
    private static async Task<SlackReply<TAnswer>?> ReadPagesAsync<TAnswer, TItem>(Func<string?, Task<SlackReply<TAnswer>>> ask, Func<IReadOnlyList<TItem>, bool> take)
        where TAnswer : SlackPageAnswerBase<TItem>
    {
        string? cursor = null;
        do
        {
            SlackReply<TAnswer> reply = await ask(cursor);
            if (reply.Answer is not { IsOk: true } page)
                return reply;

            cursor = take(page.Items) ? page.End?.NextCursor : null;
        }
        while (!string.IsNullOrEmpty(cursor));

        return null;
    }
}
