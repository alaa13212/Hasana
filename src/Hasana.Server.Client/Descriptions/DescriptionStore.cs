using Hasana.Application.RichText;

namespace Hasana.Server.Client.Descriptions;

/// <summary>Where one description is kept.</summary>
public sealed record DescriptionStore
{
    /// <summary>Saves a description, given as Markdown, and whether its writer leaves the text with it.</summary>
    public required Func<string, bool, Task<SavedDescription>> Save { get; init; }

    /// <summary>Tells that the writer left the text after its last save; null where nothing waits for that.</summary>
    public Func<Task>? Leave { get; init; }

    /// <summary>Reads the Markdown as it is saved now; null for a description that takes no files.</summary>
    public Func<Task<string>>? Read { get; init; }
}
