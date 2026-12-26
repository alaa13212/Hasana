using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Extensions;

/// <summary>When a refused change is taken back.</summary>
public static class RefusalTiming
{
    /// <summary>Makes a change by <paramref name="ask" />; a refusal that needs no answer from the server waits until the change was shown, so that taking it back shows too.</summary>
    public static async Task AskOnceShownAsync(Func<Task> ask)
    {
        try
        {
            await ask();
        }
        catch (RefusedException)
        {
            await Task.Yield();
            throw;
        }
    }
}
