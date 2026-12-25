using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;

namespace Hasana.Server.Client.Offline;

/// <summary>A text typed without a connection, stored on this device until Hasana has it.</summary>
public sealed record UnsentText
{
    public required UnsentPlace Place { get; init; }

    /// <summary>What the item it belongs to was called then.</summary>
    public required string Name { get; init; }

    /// <summary>The text as Markdown.</summary>
    public required string Text { get; init; }

    /// <summary>What stood when it was written.</summary>
    public required WrittenOver Over { get; init; }

    /// <summary>The save of its editor that says it.</summary>
    public required SaveTurn Turn { get; init; }

    /// <summary>Why Hasana did not take it; null while it only waits for a connection.</summary>
    [JsonConverter(typeof(StoredRefusalConverter))]
    public Refusal? Reason { get; init; }

    /// <summary>What the browser stores of it; null for a text that was not read from there.</summary>
    [JsonIgnore]
    public string? Stored { get; init; }

    /// <summary>Whether somebody else changed the same text meanwhile, so that the writer has to pick one.</summary>
    [JsonIgnore]
    public bool IsContested => Reason == Refusal.DescriptionChangedMeanwhile;
}
