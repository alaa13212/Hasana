namespace Hasana.Application.Push;

/// <summary>Push in the browser of the current request, as signing in, signing out and a failed re-check there change it; on the server only, never called over HTTP.</summary>
public interface IPushHere
{
    /// <summary>Ends push in the browser for anyone but the person with <paramref name="personId" />.</summary>
    Task EndForOthersAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Ends push for the person with <paramref name="personId" /> in every other browser.</summary>
    Task EndElsewhereAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Ends push in the browser.</summary>
    Task EndAsync(CancellationToken cancellationToken);

    /// <summary>Stops push in the browser until its person next opens Hasana there.</summary>
    Task SilenceAsync(CancellationToken cancellationToken);
}
