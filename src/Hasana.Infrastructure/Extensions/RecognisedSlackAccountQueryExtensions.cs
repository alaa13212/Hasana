using Hasana.Infrastructure.DailyChecks;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class RecognisedSlackAccountQueryExtensions
{
    /// <summary>The Slack accounts whose person Hasana knows, by the person's own Slack link or by a tie.</summary>
    public static IQueryable<RecognisedSlackAccount> RecognisedSlackAccounts(this HasanaDbContext db) =>
        db.SlackLinks.Select(link => new RecognisedSlackAccount { SlackUserId = link.SlackUserId, PersonId = link.PersonId, PersonName = link.Person.Name })
            .Concat(db.SlackTies.Select(tie => new RecognisedSlackAccount { SlackUserId = tie.SlackUserId, PersonId = tie.PersonId, PersonName = tie.Person.Name }));
}
