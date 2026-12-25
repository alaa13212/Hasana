using Hasana.Application.RichText;

namespace Hasana.Server.Client.Descriptions;

/// <summary>Where one text that saves itself is kept, such as a description or the title of a Private note.</summary>
public sealed record DescriptionStore
{
    /// <summary>Saves the text.</summary>
    public required Func<DescriptionSave, Task<SavedDescription>> Save { get; init; }

    /// <summary>Tells that the writer left the text after its last save; null where nothing waits for that.</summary>
    public Func<Task>? Leave { get; init; }

    /// <summary>Puts Markdown at the end of the text as it is saved by then; null for a text that takes no files.</summary>
    public Func<string, Task>? Append { get; init; }
}
