using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Slack;

/// <summary>What Slack sent the browser back with after a sign-in.</summary>
public sealed class SlackSignInAnswer
{
    private const int MAX_LENGTH = 2000;

    [RequiredText(Refusal.SlackSignInFailed, MAX_LENGTH)]
    public string Code { get; set; } = string.Empty;

    [RequiredText(Refusal.SlackSignInFailed, MAX_LENGTH)]
    public string State { get; set; } = string.Empty;
}
