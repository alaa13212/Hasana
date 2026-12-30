// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>A page of the accounts of the Slack workspace.</summary>
internal sealed record SlackAccountsAnswer : SlackPageAnswerBase<SlackAccount>
{
    [JsonPropertyName("members")]
    public IReadOnlyList<SlackAccount> Accounts { get; init; } = [];

    public override IReadOnlyList<SlackAccount> Items => Accounts;
}
