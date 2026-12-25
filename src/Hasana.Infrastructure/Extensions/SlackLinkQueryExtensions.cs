using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class SlackLinkQueryExtensions
{
    /// <summary>The Slack links messages go through: those Slack does not refuse, while Slack messages are on for the organisation and its connection has no problem.</summary>
    public static IQueryable<SlackLink> OpenSlackLinks(this HasanaDbContext db) => db.SlackLinks.AsNoTracking()
        .Where(link => !link.IsRefused && db.SlackConnections.Any(connection => connection.Problem == null) && db.Organisations.Any(organisation => organisation.IsSlackOn));
}
