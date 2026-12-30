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
        string? cursor = null;
        do
        {
            SlackReply<SlackAccountsAnswer> reply = await client.ReadAccountsAsync(token, new SlackPage(cursor), cancellationToken);
            if (reply.Answer is not { IsOk: true } page)
                return SlackFinding<IReadOnlyList<SlackAccount>>.Without(reply);

            accounts.AddRange(page.Accounts.Where(account => missing.Remove(account.Id)));
            cursor = page.End?.NextCursor;
        }
        while (missing.Count > 0 && !string.IsNullOrEmpty(cursor));

        foreach (string accountId in missing)
        {
            SlackReply<SlackAccountAnswer> reply = await client.ReadAccountAsync(token, accountId, cancellationToken);
            if (reply.Answer is { IsOk: true, Account: { } account })
                accounts.Add(account);
            else if (reply.Answer?.Error is { } error && SlackErrors.OF_PERSON.Contains(error))
                logger.LogWarning("Slack does not say who SlackUserId={SlackUserId} in ChannelId={ChannelId} is. Error={Error}", accountId, channelId, error);
            else
                return SlackFinding<IReadOnlyList<SlackAccount>>.Without(reply);
        }

        return new SlackFinding<IReadOnlyList<SlackAccount>>(accounts.Where(account => account.IsPersons).ToList());
    }

    /// <summary>What every page lists that <paramref name="ask" /> gets for the cursor of each.</summary>
    private static async Task<SlackFinding<IReadOnlyList<TItem>>> ReadAllAsync<TAnswer, TItem>(Func<string?, Task<SlackReply<TAnswer>>> ask)
        where TAnswer : SlackPageAnswerBase<TItem>
    {
        List<TItem> items = [];
        string? cursor = null;
        do
        {
            SlackReply<TAnswer> reply = await ask(cursor);
            if (reply.Answer is not { IsOk: true } page)
                return SlackFinding<IReadOnlyList<TItem>>.Without(reply);

            items.AddRange(page.Items);
            cursor = page.End?.NextCursor;
        }
        while (!string.IsNullOrEmpty(cursor));

        return new SlackFinding<IReadOnlyList<TItem>>(items);
    }
}
