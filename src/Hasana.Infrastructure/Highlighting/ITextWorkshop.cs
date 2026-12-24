namespace Hasana.Infrastructure.Highlighting;

/// <summary>Does the work on people's texts that a hostile text can make long, on a few threads of its own, of which each person gets a share.</summary>
internal interface ITextWorkshop
{
    /// <summary>The answer of <paramref name="work" />; null when it gives none within its limit, fails, or its person has too much work waiting.</summary>
    Task<T?> TryRunAsync<T>(TextWork<T> work, CancellationToken cancellationToken) where T : class;

    /// <summary>A place for work in several steps, held until it is disposed; null when none is free within <paramref name="limit" /> or the person has too much work waiting.</summary>
    Task<IHeldTextPlace?> TryTakeAsync(TextAsker asker, TimeSpan limit, CancellationToken cancellationToken);
}
