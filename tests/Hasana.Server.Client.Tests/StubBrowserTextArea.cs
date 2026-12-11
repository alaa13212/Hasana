using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserTextArea" /> that records each format applied and answers the text the test sets.</summary>
internal sealed class StubBrowserTextArea : IBrowserTextArea
{
    /// <summary>The text the text area holds after a format, or null when the browser could not apply it.</summary>
    public string? Answer { get; set; }

    public List<EditorFormat> Formats { get; } = new();

    public Task<string?> FormatAsync(ElementReference textArea, EditorFormat format)
    {
        Formats.Add(format);
        return Task.FromResult(Answer);
    }
}
