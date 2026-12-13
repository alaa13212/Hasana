using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserFiles" /> that records where files were sent and answers what the test sets.</summary>
internal sealed class StubBrowserFiles : IBrowserFiles
{
    public List<FileDestination> Sent { get; } = new();

    /// <summary>What becomes of the files picked or pasted next.</summary>
    public List<SentFile> Answer { get; } = new();

    public Task<IReadOnlyList<SentFile>> SendAsync(ElementReference source, FileDestination destination)
    {
        Sent.Add(destination);
        return Task.FromResult<IReadOnlyList<SentFile>>(Answer.ToList());
    }
}
