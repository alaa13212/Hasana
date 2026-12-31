using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/files.js</c> calls with files dropped on a part of the page, which the copy of it at <paramref name="script" /> keeps.</summary>
internal sealed class DropListener(string script, Func<IReadOnlyList<OfferedFile>, Task> dropped)
{
    [JSInvokable]
    public Task DroppedAsync(IReadOnlyList<OfferedFile> files) => dropped(files.Select(file => file with { Script = script }).ToList());
}
