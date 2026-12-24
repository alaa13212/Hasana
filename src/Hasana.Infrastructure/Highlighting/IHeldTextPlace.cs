namespace Hasana.Infrastructure.Highlighting;

/// <summary>A place in the workshop, which does one step of work at a time. Disposing it frees the place once its last step has ended.</summary>
internal interface IHeldTextPlace : IDisposable
{
    /// <summary>The answer of <paramref name="work" />; null when it gives none within <paramref name="limit" /> or fails.</summary>
    Task<T?> TryRunAsync<T>(TimeSpan limit, Func<CancellationToken, T?> work, CancellationToken cancellationToken) where T : class;
}
