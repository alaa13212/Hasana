using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests.Extensions;

internal static class FakeClockExtensions
{
    /// <summary>Waits for <paramref name="work" /> while <paramref name="clock" /> moves on.</summary>
    public static async Task PassTimeUntilAsync(this FakeTimeProvider clock, Task work)
    {
        while (!work.IsCompleted)
        {
            clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, TestContext.Current.CancellationToken);
        }

        await work;
    }
}
