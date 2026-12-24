namespace Hasana.Infrastructure.Highlighting;

/// <summary>Work on a text that holds code in <paramref name="Languages" />.</summary>
/// <param name="Do">Gives the answer, until it is told to stop.</param>
/// <param name="Limit">How long the work may wait for a free thread, and how long it may then take.</param>
internal sealed record TextWork<T>(Func<CodeHighlighter, CancellationToken, T?> Do, TimeSpan Limit, params string[] Languages) where T : class;
