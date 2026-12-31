using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserFiles" /> that records where files were sent and answers what the test sets.</summary>
internal sealed class StubBrowserFiles : IBrowserFiles
{
    public List<FileDestination> Sent { get; } = new();

    /// <summary>What becomes of the files picked next, and of each file offered to a text by its name; one not named here cannot be sent.</summary>
    public List<SentFile> Answer { get; } = new();

    /// <summary>What <see cref="TakeAsync" /> answers, once it does; null within it for files the browser could not read.</summary>
    public Task<IReadOnlyList<OfferedFile>?> Taken { get; set; } = Task.FromResult<IReadOnlyList<OfferedFile>?>(null);

    /// <summary>How many times picked files were taken off their file input unsent.</summary>
    public int DroppedCount { get; private set; }

    /// <summary>The file inputs whose files the person was let choose, in order.</summary>
    public List<ElementReference> Opened { get; } = new();

    /// <summary>What takes the files dropped on each element, by its id.</summary>
    public Dictionary<string, Func<IReadOnlyList<OfferedFile>, Task>> Drops { get; } = new();

    /// <summary>What files wait for before it is sent; null for nothing.</summary>
    public Task? Gate { get; set; }

    /// <summary>How many percent of an offered file are sent while it waits.</summary>
    public int Percent { get; set; }

    public Task OpenAsync(ElementReference source)
    {
        Opened.Add(source);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<SentFile>> SendAsync(ElementReference source, FileDestination destination, CancellationToken cancellationToken)
    {
        Sent.Add(destination);
        if (Gate is not null)
            await Gate.WaitAsync(cancellationToken).ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

        if (cancellationToken.IsCancellationRequested)
            return Answer.Select(file => new SentFile(file.Name, file.Size)).ToList();

        return Answer.ToList();
    }

    public Task<IReadOnlyList<SentFile>> DropAsync(ElementReference source)
    {
        DroppedCount++;
        return Task.FromResult<IReadOnlyList<SentFile>>([SentFile.UNNAMED]);
    }

    public Task<IReadOnlyList<OfferedFile>?> TakeAsync(ElementReference source) => Taken;

    public Task<IAsyncDisposable> WatchDropsAsync(string areaId, Func<IReadOnlyList<OfferedFile>, Task> dropped)
    {
        Drops[areaId] = dropped;
        return Task.FromResult<IAsyncDisposable>(new DropWatch(() => Drops.Remove(areaId)));
    }

    public async Task<SentFile> SendOfferedAsync(FileToSend file, Action<int> sent)
    {
        Sent.Add(file.Destination);
        sent(Percent);
        if (Gate is not null)
            await Gate;

        return Answer.Find(answer => answer.Name == file.File.Name) ?? new SentFile(file.File.Name, file.File.Size);
    }

    /// <summary>What a watch for dropped files answers, which runs <paramref name="stop" /> once disposed.</summary>
    private sealed class DropWatch(Action stop) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            stop();
            return ValueTask.CompletedTask;
        }
    }
}
