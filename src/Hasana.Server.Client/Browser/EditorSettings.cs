using System.Text.Json.Serialization;
using Hasana.Domain.Comments;

namespace Hasana.Server.Client.Browser;

/// <summary>How the formatted editor of one text box works.</summary>
public sealed record EditorSettings
{
    /// <summary>The element id of the bar whose buttons show the formats of the selected text.</summary>
    public required string ToolbarId { get; init; }

    /// <summary>The element id of the bar that shows over a phone's keyboard.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public required string PhoneBarId { get; init; }

    /// <summary>The element id of the buttons that stand on the table the cursor is in.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public required string TableToolsId { get; init; }

    /// <summary>Whether Ctrl+Enter, or Cmd+Enter on a Mac, sends the text box's form.</summary>
    public required bool IsSentByKeys { get; init; }

    /// <summary>Whether Escape and Ctrl+Enter, or Cmd+Enter on a Mac, leave the text, which <see cref="Left" /> then hears of like any other leaving.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public required bool IsLeftByKeys { get; init; }

    /// <summary>The name of the choice of a code block's language, with {0} for the block's number in the text.</summary>
    public required string CodeLanguage { get; init; }

    /// <summary>The words of the choice of no language.</summary>
    public required string NoLanguage { get; init; }

    /// <summary>The path an attachment is read from, up to its id.</summary>
    public required string FilePath { get; init; }

    /// <summary>How the names of the files that show as pictures end.</summary>
    public required IReadOnlyCollection<string> PictureEndings { get; init; }

    /// <summary>How the names of the files that play as audio end.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public required IReadOnlyCollection<string> AudioEndings { get; init; }

    /// <summary>Whether pictures and other files may be put in the text.</summary>
    public required bool CanTakeFiles { get; init; }

    /// <summary>Whether the person is offered only pictures when they choose files for the text.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public required bool IsForPicturesOnly { get; init; }

    /// <summary>The sizes a picture's address may carry.</summary>
    public required IReadOnlyCollection<string> PictureSizes { get; init; }

    /// <summary>The size of a picture whose address carries none.</summary>
    public required string DefaultPictureSize { get; init; }

    /// <summary>The kinds of item a Mention may name, as an address has them.</summary>
    public required IReadOnlyCollection<string> MentionKinds { get; init; }

    /// <summary>What a screen reader says before the name of a Mention, by its kind as an address has it.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public required IReadOnlyDictionary<string, string> MentionWords { get; init; }

    /// <summary>The schemes of the addresses a link opens.</summary>
    public required IReadOnlyCollection<string> LinkSchemes { get; init; }

    /// <summary>Runs with the reason when the person writes in the plain text box instead, and with null when they no longer do.</summary>
    [JsonIgnore]
    public Func<PlainTextReason?, Task> Explain { get; init; } = _ => Task.CompletedTask;

    /// <summary>Runs with what stands from an @ or a / up to the cursor as the person types it, and with null once they no longer do.</summary>
    [JsonIgnore]
    public Func<string?, Task> Typed { get; init; } = _ => Task.CompletedTask;

    /// <summary>Runs with the name of a key pressed for the menu that shows at the cursor.</summary>
    [JsonIgnore]
    public Func<string, Task> MenuKeyPressed { get; init; } = _ => Task.CompletedTask;

    /// <summary>Runs once the person left the text and its bar for elsewhere in the page.</summary>
    [JsonIgnore]
    public Func<Task> Left { get; init; } = () => Task.CompletedTask;

    /// <summary>Runs with a link the person pressed, and with null once the cursor left it.</summary>
    [JsonIgnore]
    public Func<LinkText?, Task> LinkPressed { get; init; } = _ => Task.CompletedTask;

    /// <summary>Runs at once when files are pasted, dropped or chosen in the text, also in one that takes none; <see cref="FilesOffered" /> runs with them later, once the editor has loaded or failed.</summary>
    [JsonIgnore]
    public Func<Task> FilesComing { get; init; } = () => Task.CompletedTask;

    /// <summary>Runs with files pasted, dropped or chosen for the text, also for a text that takes none.</summary>
    [JsonIgnore]
    public Func<IReadOnlyList<OfferedFile>, Task> FilesOffered { get; init; } = _ => Task.CompletedTask;

    /// <summary>Runs once a paste stands in the text without some of its pictures or files, which cannot be read or which the text does not take.</summary>
    [JsonIgnore]
    public Func<Task> FilesLeftOut { get; init; } = () => Task.CompletedTask;

    /// <summary>Runs with the size of the picture the person selected, and with null once none is.</summary>
    [JsonIgnore]
    public Func<PictureSize?, Task> PictureSelected { get; init; } = _ => Task.CompletedTask;

    /// <summary>Runs with the table the cursor is in when it moves into one or what may be deleted changes, and with null once it is in none.</summary>
    [JsonIgnore]
    public Func<TableAtCursor?, Task> TableChanged { get; init; } = _ => Task.CompletedTask;

    /// <summary>Answers where the files with some ids stand, by id, without those that are ready or not there.</summary>
    [JsonIgnore]
    public Func<IReadOnlyList<long>, Task<IReadOnlyDictionary<long, FileState>>> FindFileStates { get; init; } =
        _ => Task.FromResult<IReadOnlyDictionary<long, FileState>>(new Dictionary<long, FileState>());

    /// <summary>Answers the path of the page that shows what the address of a pressed Mention names; null for none.</summary>
    [JsonIgnore]
    public Func<string, Task<string?>> MentionPressed { get; init; } = _ => Task.FromResult<string?>(null);

    /// <summary>Answers the words and address of a Mention of the item at a pasted address of Hasana; null when it stays a link.</summary>
    [JsonIgnore]
    public Func<string, Task<LinkText?>> AddressPasted { get; init; } = _ => Task.FromResult<LinkText?>(null);
}
