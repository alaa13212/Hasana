using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserCelebrations" /> that records what played, each playing until the test ends it or another begins.</summary>
internal sealed class StubBrowserCelebrations : IBrowserCelebrations
{
    private TaskCompletionSource _playing = new();

    public List<Celebration> Played { get; } = new();

    /// <summary>How many times something played, whether one celebration or several together.</summary>
    public int Playings { get; private set; }

    /// <summary>Completes when the page shows; it does unless the test says otherwise.</summary>
    public Task Shown { get; set; } = Task.CompletedTask;

    public Task PlayAsync(ElementReference canvas, IReadOnlyList<Celebration> celebrations)
    {
        End();
        Played.AddRange(celebrations);
        Playings++;
        _playing = new TaskCompletionSource();
        return _playing.Task;
    }

    public Task WhenShownAsync() => Shown;

    public void End() => _playing.TrySetResult();
}
