using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Slack;

namespace Hasana.Application.DailyChecks;

/// <summary>A Slack account and the person a workspace admin says it belongs to.</summary>
public sealed class SlackTieForm
{
    /// <summary>Slack's id of the account.</summary>
    [RequiredText(Refusal.UnknownSlackAccount, SlackLink.MAX_USER_ID_LENGTH)]
    public string AccountId { get; set; } = string.Empty;

    public long PersonId { get; set; }
}
