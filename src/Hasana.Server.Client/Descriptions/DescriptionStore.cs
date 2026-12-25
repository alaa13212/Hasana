using Hasana.Application.RichText;

namespace Hasana.Server.Client.Descriptions;

/// <summary>Where one description is kept.</summary>
public sealed record DescriptionStore
{
    /// <summary>Saves the description.</summary>
    public required Func<DescriptionSave, Task<SavedDescription>> Save { get; init; }

    /// <summary>Tells that the writer left the text after its last save; null where nothing waits for that.</summary>
    public Func<Task>? Leave { get; init; }

    /// <summary>Puts Markdown at the end of the description as it is saved by then; null for a description that takes no files.</summary>
    public Func<string, Task>? Append { get; init; }
}
