using System.Text.Json.Serialization;

namespace Hasana.Server.Client.Browser;

/// <summary>How the formatted editor of one text box works.</summary>
public sealed record EditorSettings
{
    /// <summary>The element id of the bar whose buttons show the formats of the selected text.</summary>
    public required string ToolbarId { get; init; }

    /// <summary>Whether Ctrl+Enter, or Cmd+Enter on a Mac, sends the text box's form.</summary>
    public required bool IsSentByKeys { get; init; }

    /// <summary>The name of the choice of a code block's language, with {0} for the block's number in the text.</summary>
    public required string CodeLanguage { get; init; }

    /// <summary>The words of the choice of no language.</summary>
    public required string NoLanguage { get; init; }

    /// <summary>The path an attachment is read from, up to its id.</summary>
    public required string FilePath { get; init; }

    /// <summary>How the names of the files that show as pictures end.</summary>
    public required IReadOnlyCollection<string> PictureEndings { get; init; }

    /// <summary>The sizes a picture's address may carry.</summary>
    public required IReadOnlyCollection<string> PictureSizes { get; init; }

    /// <summary>The size of a picture whose address carries none.</summary>
    public required string DefaultPictureSize { get; init; }

    /// <summary>The kinds of item a Mention may name, as an address has them.</summary>
    public required IReadOnlyCollection<string> MentionKinds { get; init; }

    /// <summary>The schemes of the addresses a link opens.</summary>
    public required IReadOnlyCollection<string> LinkSchemes { get; init; }

    /// <summary>Runs with the reason when the person writes in the plain text box instead, and with null when they no longer do.</summary>
    [JsonIgnore]
    public Func<PlainTextReason?, Task> Explain { get; init; } = _ => Task.CompletedTask;
}
