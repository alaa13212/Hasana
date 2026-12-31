using Hasana.Domain.Slack;

namespace Hasana.Application.DailyChecks;

/// <summary>A tie a workspace admin made of the Slack account with <paramref name="AccountId" />, under the name Slack showed for it then, to a person.</summary>
public sealed record SlackTieView(long Id, string AccountId, string AccountName, long PersonId, string PersonName)
{
    /// <summary>The view of <paramref name="tie" />, read with its person.</summary>
    public static SlackTieView From(SlackTie tie) => new(tie.Id, tie.SlackUserId, tie.AccountName, tie.PersonId, tie.Person.Name);
}
