using Hasana.Application.RichText;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Descriptions;

/// <summary>Where one text that saves itself is kept, such as a description or the title of a Private note.</summary>
public sealed record DescriptionStore
{
    /// <summary>Which text it is.</summary>
    public required UnsentPlace Place { get; init; }

    /// <summary>What the item it belongs to is called now.</summary>
    public required Func<string> Name { get; init; }

    /// <summary>Where the text is stored on this device while Hasana cannot be reached.</summary>
    public required IUnsentTexts Unsent { get; init; }

    /// <summary>Saves the text.</summary>
    public required Func<DescriptionSave, Task<SavedDescription>> Save { get; init; }

    /// <summary>Tells that the writer left the text after its last save; null where nothing waits for that.</summary>
    public Func<Task>? Leave { get; init; }

    /// <summary>Puts Markdown at the end of the text as it is saved by then; null for a text that is saved as a whole instead.</summary>
    public Func<string, Task>? Append { get; init; }
}
