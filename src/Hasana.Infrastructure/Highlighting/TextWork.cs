namespace Hasana.Infrastructure.Highlighting;

/// <summary>Work on a text, which takes one of the places of <paramref name="Place" />.</summary>
/// <param name="Do">Gives the answer, until it is told to stop.</param>
/// <param name="Limit">How long the work may take, the wait for a place included.</param>
internal sealed record TextWork<T>(TextPlace Place, TimeSpan Limit, Func<CancellationToken, T?> Do) where T : class;
