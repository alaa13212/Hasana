using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserCelebrations" /> that records what played, each playing until the test ends it or another begins.</summary>
internal sealed class StubBrowserCelebrations : IBrowserCelebrations
{
    private TaskCompletionSource _playing = new();

    public List<Celebration> Played { get; } = new();

    public Task PlayAsync(ElementReference canvas, Celebration celebration)
    {
        End();
        Played.Add(celebration);
        _playing = new TaskCompletionSource();
        return _playing.Task;
    }

    public void End() => _playing.TrySetResult();
}
