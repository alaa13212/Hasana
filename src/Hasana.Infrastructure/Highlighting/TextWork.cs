namespace Hasana.Infrastructure.Highlighting;

/// <summary>Work on a text, which takes one of the places <paramref name="Asker" /> asks for.</summary>
/// <param name="Limit">How long the work may take, the wait for a place included.</param>
/// <param name="Do">Gives the answer, until it is told to stop.</param>
internal sealed record TextWork<T>(TextAsker Asker, TimeSpan Limit, Func<CancellationToken, T?> Do) where T : class;
