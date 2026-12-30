// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>One page of a list from Slack.</summary>
internal abstract record SlackPageAnswerBase<TItem> : SlackAnswer
{
    [JsonPropertyName("response_metadata")]
    public SlackPageEnd? End { get; init; }

    /// <summary>What the page lists.</summary>
    [JsonIgnore]
    public abstract IReadOnlyList<TItem> Items { get; }
}

/// <summary>What stands at the end of a page: the cursor of the next, empty or null after the last.</summary>
internal sealed record SlackPageEnd([property: JsonPropertyName("next_cursor")] string? NextCursor);
