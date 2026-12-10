using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserEditor" /> that remembers what each editor started with and lets the test type into it.</summary>
internal sealed class StubBrowserEditor : IBrowserEditor
{
    private Func<string, Task>? _onChanged;

    public string? Html { get; private set; }

    public List<EditorFormat> Formats { get; } = new();

    public Task<IAsyncDisposable> AttachAsync(EditorBinding binding)
    {
        Html = binding.Html;
        _onChanged = binding.OnChanged;
        return Task.FromResult<IAsyncDisposable>(new Handle());
    }

    public Task FormatAsync(ElementReference element, EditorFormat format)
    {
        Formats.Add(format);
        return Task.CompletedTask;
    }

    /// <summary>Does what typing <paramref name="html" /> into the editor does.</summary>
    public Task TypeAsync(string html) => _onChanged!(html);

    private sealed class Handle : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
