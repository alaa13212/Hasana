using System.Text.Json.Serialization;

namespace Hasana.Server.Client.Browser;

/// <summary>How the formatted editor of one text box works.</summary>
public sealed record EditorSettings
{
    /// <summary>The element id of the bar whose buttons show the formats of the selected text.</summary>
    public required string ToolbarId { get; init; }

    /// <summary>Whether Ctrl+Enter, or Cmd+Enter on a Mac, sends the text box's form.</summary>
    public required bool IsSentByKeys { get; init; }

    /// <summary>The name of the choice of a code block's language.</summary>
    public required string Language { get; init; }

    /// <summary>The words of the choice of no language.</summary>
    public required string NoLanguage { get; init; }

    /// <summary>The path an attachment is read from, up to its id.</summary>
    public required string FilePath { get; init; }

    /// <summary>How the names of the files that show as pictures end.</summary>
    public required IReadOnlyCollection<string> PictureEndings { get; init; }

    /// <summary>Runs with the reason when the person writes in the plain text box instead, and with null when they no longer do.</summary>
    [JsonIgnore]
    public Func<PlainTextReason?, Task> Explain { get; init; } = _ => Task.CompletedTask;
}
