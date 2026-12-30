using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Slack;

internal sealed class SlackDirectory(ISlackClient client, ILogger<SlackDirectory> logger) : ISlackDirectory
{
    public Task<SlackFinding<IReadOnlyList<FoundSlackChannel>>> ReadChannelsAsync(string token, CancellationToken cancellationToken) =>
        ReadAllAsync<SlackChannelsAnswer, FoundSlackChannel>(cursor => client.ReadChannelsAsync(token, new SlackPage(cursor), cancellationToken));

    public Task<SlackFinding<IReadOnlyList<string>>> ReadMembersAsync(string token, string channelId, CancellationToken cancellationToken) =>
        ReadAllAsync<SlackMembersAnswer, string>(cursor => client.ReadMembersAsync(token, new SlackPage(cursor, channelId), cancellationToken));

    public async Task<SlackFinding<IReadOnlyList<SlackAccount>>> ReadPeopleAsync(string token, string channelId, CancellationToken cancellationToken)
    {
        SlackFinding<IReadOnlyList<string>> members = await ReadMembersAsync(token, channelId, cancellationToken);
        return members.Found is { } memberIds
            ? await ReadAccountsAsync(token, new AskedAccounts(memberIds.ToHashSet(), channelId), cancellationToken)
            : new SlackFinding<IReadOnlyList<SlackAccount>>(null, members.Error, members.Trouble);
    }

    public Task<SlackFinding<IReadOnlyList<SlackAccount>>> ReadAccountsAsync(string token, IReadOnlySet<string> accountIds, CancellationToken cancellationToken) =>
        ReadAccountsAsync(token, new AskedAccounts(accountIds, null), cancellationToken);

    public async Task<SlackFinding<SlackAccount>> ReadAccountAsync(string token, string accountId, CancellationToken cancellationToken)
    {
        SlackFinding<SlackAccount> account = await FindAccountAsync(token, accountId, cancellationToken);
        return account.Error == SlackErrors.NO_ACCOUNT ? account : NamelessWhenUndescribed(account, new AskedAccount(accountId, null));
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

    /// <summary>The people among the accounts of <paramref name="asked" />; one Slack does not describe has only an id.</summary>
    private async Task<SlackFinding<IReadOnlyList<SlackAccount>>> ReadAccountsAsync(string token, AskedAccounts asked, CancellationToken cancellationToken)
    {
        if (asked.Ids.Count == 0)
            return new SlackFinding<IReadOnlyList<SlackAccount>>([]);

        HashSet<string> missing = asked.Ids.ToHashSet();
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
            SlackFinding<SlackAccount> account = NamelessWhenUndescribed(await FindAccountAsync(token, accountId, cancellationToken), new AskedAccount(accountId, asked.ChannelId));
            if (account.Found is not { } found)
                return new SlackFinding<IReadOnlyList<SlackAccount>>(null, account.Error, account.Trouble);

            accounts.Add(found);
        }

        return new SlackFinding<IReadOnlyList<SlackAccount>>(accounts.Where(account => account.IsPersons).ToList());
    }

    /// <summary>The account with <paramref name="accountId" /> as Slack describes it.</summary>
    private async Task<SlackFinding<SlackAccount>> FindAccountAsync(string token, string accountId, CancellationToken cancellationToken)
    {
        SlackReply<SlackAccountAnswer> reply = await client.ReadAccountAsync(token, accountId, cancellationToken);
        return reply.Answer is { IsOk: true, Account: { } account } ? new SlackFinding<SlackAccount>(account) : SlackFinding<SlackAccount>.Without(reply);
    }

    /// <summary>What <paramref name="found" /> holds, or the account of <paramref name="asked" /> with only its id when Slack refused to describe it alone.</summary>
    private SlackFinding<SlackAccount> NamelessWhenUndescribed(SlackFinding<SlackAccount> found, AskedAccount asked)
    {
        if (found.Error is not { } error || !SlackErrors.OF_PERSON.Contains(error))
            return found;

        logger.LogWarning("Slack does not say who SlackUserId={SlackUserId} in ChannelId={ChannelId} is. Error={Error}", asked.Id, asked.ChannelId, error);
        return new SlackFinding<SlackAccount>(new SlackAccount { Id = asked.Id });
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

    /// <summary>An account asked for, and the channel it is a member of; null when it is asked for by itself.</summary>
    private readonly record struct AskedAccount(string Id, string? ChannelId);

    /// <summary>Accounts asked for, and the channel they are the members of; null when they are asked for by themselves.</summary>
    private readonly record struct AskedAccounts(IReadOnlySet<string> Ids, string? ChannelId);
}
