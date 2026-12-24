using System.Collections.Concurrent;

namespace Hasana.Infrastructure.Highlighting;

internal sealed class CodeHighlighters(Func<ICodeHighlighter> newHighlighter) : ICodeHighlighters
{
    /// <summary>How long reading one text may take once its language is loaded.</summary>
    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(4);

    private readonly ConcurrentBag<ICodeHighlighter> _free = new();

    public IReadOnlyList<IReadOnlyList<CodeSpan>>? Read(IReadOnlyList<string> lines, string language, CancellationToken cancellationToken)
    {
        ICodeHighlighter highlighter = _free.TryTake(out ICodeHighlighter? kept) ? kept : newHighlighter();
        bool hasColours = highlighter.Load(language);
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(READ_LIMIT);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<IReadOnlyList<CodeSpan>>? spans = hasColours ? highlighter.Read(lines, language, time.Token) : null;
            _free.Add(highlighter);
            return spans;
        }
        catch (OperationCanceledException)
        {
            _free.Add(highlighter);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"Code in {language} was not read within {READ_LIMIT}.");
        }
    }
}
