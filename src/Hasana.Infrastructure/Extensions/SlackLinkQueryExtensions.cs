using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Slack;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class SlackLinkQueryExtensions
{
    /// <summary>The Slack links messages go through: those Slack does not refuse, while Slack messages are on for the organisation and its connection has no problem.</summary>
    public static IQueryable<SlackLink> OpenSlackLinks(this HasanaDbContext db) => db.SlackLinks.AsNoTracking()
        .Where(link => !link.IsRefused && db.SlackConnections.Any(connection => connection.Problem == null) && db.Organisations.Any(organisation => organisation.IsSlackOn));

    /// <summary>Names each of <paramref name="accounts" />, in their order: by the person linked to it, or as Slack shows it when nobody is.</summary>
    public static async Task<IReadOnlyList<NamedAccount>> NameAccountsAsync(this HasanaDbContext db, IReadOnlyList<SlackAccount> accounts, CancellationToken cancellationToken)
    {
        string[] accountIds = accounts.Select(account => account.Id).ToArray();
        var linked = await db.SlackLinks.Where(link => accountIds.Contains(link.SlackUserId)).Select(link => new { link.SlackUserId, link.PersonId, link.Person.Name })
            .ToDictionaryAsync(link => link.SlackUserId, cancellationToken);
        return accounts.Select(account => linked.TryGetValue(account.Id, out var link)
            ? new NamedAccount(account.Id, link.Name, link.PersonId)
            : new NamedAccount(account.Id, account.ShownName, null)).ToList();
    }
}
