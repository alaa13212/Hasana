namespace Hasana.Infrastructure.DailyChecks;

/// <summary>A Slack account whose person Hasana knows, by their Slack link or a tie.</summary>
internal sealed record RecognisedSlackAccount
{
    public required string SlackUserId { get; init; }

    public required long PersonId { get; init; }

    public required string PersonName { get; init; }
}
