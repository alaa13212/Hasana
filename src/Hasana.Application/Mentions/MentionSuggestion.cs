using System.Text.Json.Serialization;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;

namespace Hasana.Application.Mentions;

/// <summary>An item a person can mention.</summary>
public sealed record MentionSuggestion
{
    /// <summary>What a Mention of the item points at.</summary>
    public required MentionLink Link { get; init; }

    public required string Name { get; init; }

    /// <summary>What tells the item from others of its name: a person's teams, or the project of a task when the reader may read it.</summary>
    public IReadOnlyList<string> Places { get; init; } = [];

    /// <summary>Whether the item is a closed task.</summary>
    public bool IsClosed { get; init; }

    /// <summary>Whether the item is a person who cannot read the task written on until a Mention makes them follow it.</summary>
    public bool IsLetIn { get; init; }

    /// <summary>The Markdown link that mentions the item.</summary>
    [JsonIgnore]
    public string Markdown => $"[{Link.TextFor(Name).EscapeMarkdownLinkText()}]({Link.ToAddress()})";
}
