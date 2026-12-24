using System.Diagnostics;

namespace Hasana.Server.Apis.Tests;

/// <summary>Waits for what comes in its own time, such as the colours of code.</summary>
internal static class CodeWaits
{
    private static readonly TimeSpan LIMIT = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PAUSE = TimeSpan.FromMilliseconds(100);

    /// <summary>Tries <paramref name="isReady" /> until it holds; fails when it never does.</summary>
    public static async Task UntilAsync(Func<Task<bool>> isReady)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!await isReady())
        {
            Assert.True(watch.Elapsed < LIMIT, "What the test waits for never came.");
            await Task.Delay(PAUSE, TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }
}
