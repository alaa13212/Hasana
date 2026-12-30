using Hasana.Domain.Slack;
using Hasana.Infrastructure.DailyChecks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Slack;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class SlackLinkQueryExtensions
{
    /// <summary>The Slack links messages go through: those Slack does not refuse, while Slack messages are on for the organisation and its connection has no problem.</summary>
    public static IQueryable<SlackLink> OpenSlackLinks(this HasanaDbContext db) => db.SlackLinks.AsNoTracking()
        .Where(link => !link.IsRefused && db.SlackConnections.Any(connection => connection.Problem == null) && db.Organisations.Any(organisation => organisation.IsSlackOn));

    /// <summary>Names each of <paramref name="accounts" />, in their order: by the person it is known as, or as Slack shows it when nobody is.</summary>
    public static async Task<IReadOnlyList<NamedAccount>> NameAccountsAsync(this HasanaDbContext db, IReadOnlyList<SlackAccount> accounts, CancellationToken cancellationToken)
    {
        string[] accountIds = accounts.Select(account => account.Id).ToArray();
        Dictionary<string, RecognisedSlackAccount> recognised = await db.RecognisedSlackAccounts().Where(account => accountIds.Contains(account.SlackUserId))
            .ToDictionaryAsync(account => account.SlackUserId, cancellationToken);
        return accounts.Select(account => recognised.TryGetValue(account.Id, out RecognisedSlackAccount? known)
            ? new NamedAccount(account.Id, known.PersonName, known.PersonId)
            : new NamedAccount(account.Id, account.ShownName, null)).ToList();
    }
}
