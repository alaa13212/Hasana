// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>A page of the ids of a channel's members.</summary>
internal sealed record SlackMembersAnswer : SlackPageAnswerBase<string>
{
    [JsonPropertyName("members")]
    public IReadOnlyList<string> Members { get; init; } = [];

    public override IReadOnlyList<string> Items => Members;
}
