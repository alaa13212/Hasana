using Hasana.Domain.Comments;
using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserTextArea" /> that records each format applied and answers the text the test sets.</summary>
internal sealed class StubBrowserTextArea : IBrowserTextArea
{
    /// <summary>The text the text area holds after a change; null when the browser could not make it, or for what was put in for files alone.</summary>
    public string? Answer { get; set; }

    /// <summary>The HTML an editor makes of its text; null for one without an editor.</summary>
    public string? Html { get; set; }

    /// <summary>What the browser waits for before it answers that HTML.</summary>
    public Task Reading { get; set; } = Task.CompletedTask;

    public List<EditorFormat> Formats { get; } = new();

    /// <summary>The changes made to a table, in order.</summary>
    public List<TableEdit> TableEdits { get; } = new();

    /// <summary>How many times the last change was taken back.</summary>
    public int UndoCount { get; private set; }

    /// <summary>What was put in the text for each file offered, in order.</summary>
    public List<FileInText> Files { get; } = new();

    /// <summary>What the editor waits for before it answers that a file was put in the text.</summary>
    public Task Putting { get; set; } = Task.CompletedTask;

    /// <summary>The addresses of the files taken out of a text, in order.</summary>
    public List<string> Removed { get; } = new();

    /// <summary>Whether the text areas have left the page.</summary>
    public bool IsGone { get; set; }

    /// <summary>Has the text box take what was typed in the editor when the page next asks for it; null for nothing.</summary>
    public Func<Task>? Unflushed { get; set; }

    /// <summary>The sizes set for the selected picture, in order.</summary>
    public List<PictureSize> Sizes { get; } = new();

    /// <summary>How many times the person was let choose files.</summary>
    public int PickCount { get; private set; }

    /// <summary>What a file input beside the text holds, offered to the text whose editor started first.</summary>
    public List<OfferedFile> Picked { get; } = new();

    /// <summary>What the editor waits for before it takes picked files.</summary>
    public Task Offering { get; set; } = Task.CompletedTask;

    /// <summary>Whether the editor's script did not load, which leaves picked files to the page.</summary>
    public bool IsScriptMissing { get; set; }

    /// <summary>The settings of each editor started, in order.</summary>
    public List<EditorSettings> Started { get; } = new();

    /// <summary>What each editor waits for before it has started.</summary>
    public Task Loading { get; set; } = Task.CompletedTask;

    /// <summary>How many times an editor was asked for its files again.</summary>
    public int FileRefreshCount { get; private set; }

    /// <summary>The link at the cursor, or the selected words.</summary>
    public LinkText Link { get; set; } = new(string.Empty, string.Empty);

    /// <summary>The links set, in order.</summary>
    public List<LinkText> Links { get; } = new();

    /// <summary>What was put in place of what was typed for a menu, in order.</summary>
    public List<string> Replaced { get; } = new();

    /// <summary>The signs typed for the person, in order.</summary>
    public List<char> Signs { get; } = new();

    /// <summary>The boxes shown at the cursor, in order, with null for each time none did.</summary>
    public List<EditorBox?> Boxes { get; } = new();

    public async Task<IAsyncDisposable> StartEditorAsync(ElementReference textArea, EditorSettings settings)
    {
        Started.Add(settings);
        await Loading;
        return new MemoryStream();
    }

    public async Task<string?> ReadHtmlAsync(ElementReference textArea, string markdown)
    {
        await Reading;
        return Html;
    }

    public Task<string?> FormatAsync(ElementReference textArea, EditorFormat format)
    {
        Formats.Add(format);
        return Task.FromResult(Answer);
    }

    public Task<string?> EditTableAsync(ElementReference textArea, TableEdit edit)
    {
        TableEdits.Add(edit);
        return Task.FromResult(Answer);
    }

    public Task<string?> UndoAsync(ElementReference textArea)
    {
        UndoCount++;
        return Task.FromResult(Answer);
    }

    public Task<LinkText> ReadLinkAsync(ElementReference textArea) => Task.FromResult(Link);

    public Task<string?> SetLinkAsync(ElementReference textArea, LinkText link)
    {
        Links.Add(link);
        return Task.FromResult(Answer);
    }

    public Task<string?> ReplaceTypedAsync(ElementReference textArea, string markdown)
    {
        Replaced.Add(markdown);
        return Task.FromResult<string?>(Answer ?? string.Concat(Replaced));
    }

    public Task<string?> TypeSignAsync(ElementReference textArea, char sign)
    {
        Signs.Add(sign);
        return Task.FromResult(Answer);
    }

    public Task ShowBoxAsync(ElementReference textArea, EditorBox? box)
    {
        Boxes.Add(box);
        return Task.CompletedTask;
    }

    public Task RefreshFilesAsync(ElementReference textArea)
    {
        FileRefreshCount++;
        return Task.CompletedTask;
    }

    public Task<string?> RemoveFileAsync(ElementReference textArea, string address)
    {
        Removed.Add(address);
        return Task.FromResult(Answer);
    }

    public Task FlushAsync(ElementReference textArea)
    {
        Func<Task>? flush = Unflushed;
        Unflushed = null;
        return flush?.Invoke() ?? Task.CompletedTask;
    }

    public Task PickFilesAsync(ElementReference textArea)
    {
        PickCount++;
        return Task.CompletedTask;
    }

    public async Task<bool> OfferFilesAsync(ElementReference textArea, ElementReference source)
    {
        if (IsScriptMissing)
            return false;

        await Offering;
        _ = Started[0].FilesOffered(Picked);
        return true;
    }

    public async Task<string?> PutFileAsync(ElementReference textArea, FileInText file)
    {
        Files.Add(file);
        await Putting;
        if (IsGone || IsScriptMissing)
            return null;

        return Answer ?? (file.Markdown is null ? null : string.Concat(Files.Select(put => put.Markdown)));
    }

    public Task<string?> SetPictureSizeAsync(ElementReference textArea, PictureSize size)
    {
        Sizes.Add(size);
        return Task.FromResult(Answer);
    }
}
