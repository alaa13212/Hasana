namespace Hasana.Infrastructure.Highlighting;

/// <summary>Does the work on people's texts that a hostile text can make long, on a few threads of its own.</summary>
internal interface ITextWorkshop
{
    /// <summary>The answer of <paramref name="work" />; null when it gives none within its limit or fails.</summary>
    Task<T?> TryRunAsync<T>(TextWork<T> work, CancellationToken cancellationToken) where T : class;
}
