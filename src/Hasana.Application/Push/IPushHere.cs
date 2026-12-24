namespace Hasana.Application.Push;

/// <summary>Push in the browser of the current request, as signing in and out there changes it; on the server only, never called over HTTP.</summary>
public interface IPushHere
{
    /// <summary>Ends push in the browser for anyone but the person with <paramref name="personId" />.</summary>
    Task EndForOthersAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Ends push in the browser.</summary>
    Task EndAsync(CancellationToken cancellationToken);
}
