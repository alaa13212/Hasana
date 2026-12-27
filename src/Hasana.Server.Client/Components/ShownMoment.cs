namespace Hasana.Server.Client.Components;

/// <summary>Numbers what happens to what is shown, to tell what came first.</summary>
internal static class ShownMoment
{
    private static long _last;

    /// <summary>A moment later than every one before.</summary>
    public static long Next() => Interlocked.Increment(ref _last);
}
