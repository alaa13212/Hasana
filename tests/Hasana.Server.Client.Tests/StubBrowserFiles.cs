using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserFiles" /> that records where files were sent and answers what the test sets.</summary>
internal sealed class StubBrowserFiles : IBrowserFiles
{
    public List<FileDestination> Sent { get; } = new();

    /// <summary>What becomes of the files picked next, and of each file offered to a text by its name; one not named here cannot be sent.</summary>
    public List<SentFile> Answer { get; } = new();

    /// <summary>What a file offered to a text waits for before it is sent; null for nothing.</summary>
    public Task? Gate { get; set; }

    /// <summary>How many percent of an offered file are sent while it waits.</summary>
    public int Percent { get; set; }

    public Task<IReadOnlyList<SentFile>> SendAsync(ElementReference source, FileDestination destination)
    {
        Sent.Add(destination);
        return Task.FromResult<IReadOnlyList<SentFile>>(Answer.ToList());
    }

    public async Task<SentFile> SendOfferedAsync(FileToSend file, Action<int> sent)
    {
        Sent.Add(file.Destination);
        sent(Percent);
        if (Gate is not null)
            await Gate;

        return Answer.Find(answer => answer.Name == file.File.Name) ?? new SentFile(file.File.Name, file.File.Size);
    }
}
