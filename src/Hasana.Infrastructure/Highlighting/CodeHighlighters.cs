using System.Collections.Concurrent;

namespace Hasana.Infrastructure.Highlighting;

internal sealed class CodeHighlighters(Func<ICodeHighlighter> newHighlighter) : ICodeHighlighters
{
    /// <summary>How long reading one text may take once its language is loaded.</summary>
    internal static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(4);

    private readonly ConcurrentStack<ICodeHighlighter> _free = new();

    public void Load(IEnumerable<string> languages, CancellationToken cancellationToken)
    {
        ICodeHighlighter highlighter = Take();
        foreach (string language in languages)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            highlighter.Load(language);
        }

        _free.Push(highlighter);
    }

    public IReadOnlyList<IReadOnlyList<CodeSpan>>? Read(IReadOnlyList<string> lines, string language, CancellationToken cancellationToken)
    {
        ICodeHighlighter highlighter = Take();
        bool hasColours = highlighter.Load(language);
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(READ_LIMIT);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<IReadOnlyList<CodeSpan>>? spans = hasColours ? highlighter.Read(lines, language, time.Token) : null;
            _free.Push(highlighter);
            return spans;
        }
        catch (OperationCanceledException)
        {
            _free.Push(highlighter);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"Code in {language} was not read within {READ_LIMIT}.");
        }
    }

    /// <summary>The highlighter that was used last of the free ones, or a new one.</summary>
    private ICodeHighlighter Take() => _free.TryPop(out ICodeHighlighter? kept) ? kept : newHighlighter();
}
