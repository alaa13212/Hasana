using Hasana.Domain.Comments;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/editing.js</c>, <c>js/typed.js</c> and <c>js/tableTools.js</c> call as a person writes.</summary>
internal sealed class EditorListener(EditorSettings settings)
{
    [JSInvokable]
    public Task PlainAsync(string? reason) => settings.Explain(reason is null ? null : Enum.Parse<PlainTextReason>(reason, ignoreCase: true));

    [JSInvokable]
    public Task TypedAsync(string? typed) => settings.Typed(typed);

    [JSInvokable]
    public Task MenuKeyAsync(string key) => settings.MenuKeyPressed(key);

    [JSInvokable]
    public Task LeftAsync() => settings.Left();

    [JSInvokable]
    public Task LinkPressedAsync(LinkText? link) => settings.LinkPressed(link);

    [JSInvokable]
    public Task FilesComingAsync() => settings.FilesComing();

    [JSInvokable]
    public Task FilesOfferedAsync(IReadOnlyList<OfferedFile> files) => settings.FilesOffered(files);

    [JSInvokable]
    public Task FilesLeftOutAsync() => settings.FilesLeftOut();

    [JSInvokable]
    public Task PictureSelectedAsync(string? size) => settings.PictureSelected(size is null ? null : Enum.Parse<PictureSize>(size, ignoreCase: true));

    [JSInvokable]
    public Task TableAsync(TableAtCursor? table) => settings.TableChanged(table);

    [JSInvokable]
    public Task<IReadOnlyDictionary<long, FileState>> FileStatesAsync(IReadOnlyList<long> ids) => settings.FindFileStates(ids);

    [JSInvokable]
    public Task<string?> MentionPressedAsync(string address) => settings.MentionPressed(address);

    [JSInvokable]
    public Task<LinkText?> AddressPastedAsync(string address) => settings.AddressPasted(address);
}
