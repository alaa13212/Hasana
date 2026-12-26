using System.Diagnostics;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;

namespace Hasana.Infrastructure.Highlighting;

internal sealed class CodeHighlighter : ICodeHighlighter
{
    /// <summary>The longest line that gets colours.</summary>
    private const int MAX_LINE_LENGTH = 2_000;

    /// <summary>How deep the parts of code may nest before it stays without colours.</summary>
    private const int MAX_DEPTH = 1_000;

    /// <summary>How many coloured parts a text may have before it stays without colours.</summary>
    private const int MAX_SPANS = 200_000;

    private readonly Registry _registry = new(new RegistryOptions(ThemeName.LightPlus));

    /// <summary>How long the first read of a line may take. A line that takes longer is read once more, for as long as its text has left: the first use of a grammar and a busy server are slow.</summary>
    public TimeSpan LineLimit { get; init; } = TimeSpan.FromMilliseconds(200);

    public bool Load(string language)
    {
        if (GrammarOf(language) is not { } grammar)
            return false;

        grammar.TokenizeLine(string.Empty);
        return true;
    }

    public IReadOnlyList<IReadOnlyList<CodeSpan>>? Read(IReadOnlyList<string> lines, string language, CancellationToken cancellationToken)
    {
        if (GrammarOf(language) is not { } grammar)
            return null;

        List<IReadOnlyList<CodeSpan>> read = new(lines.Count);
        TimeBudget time = new(CodeHighlighters.READ_LIMIT);
        IStateStack? state = null;
        int count = 0;
        foreach (string line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (line.Length > MAX_LINE_LENGTH)
            {
                read.Add([]);
                continue;
            }

            long started = Stopwatch.GetTimestamp();
            ITokenizeLineResult result = grammar.TokenizeLine(line, state, LineLimit);
            if (Stopwatch.GetElapsedTime(started) >= LineLimit)
                result = ReadAgain(limit => grammar.TokenizeLine(line, state, limit), time);

            state = result.RuleStack;
            List<CodeSpan> spans = SpansOf(result.Tokens, line.Length);
            count += spans.Count;
            if (count > MAX_SPANS || state is StateStack { Depth: > MAX_DEPTH })
                return null;

            read.Add(spans);
        }

        return read;
    }

    /// <summary>The whole of a line read by <paramref name="read" /> in what is left of <paramref name="time" />; stops the text when that is too short.</summary>
    private static ITokenizeLineResult ReadAgain(Func<TimeSpan, ITokenizeLineResult> read, TimeBudget time)
    {
        TimeSpan left = time.Left;
        ITokenizeLineResult? result = left > TimeSpan.Zero ? read(left) : null;
        return result is not null && time.Left > TimeSpan.Zero ? result : throw new OperationCanceledException("A line took all the time its text had.");
    }

    private IGrammar? GrammarOf(string language) => CodeLanguages.ScopeOf(language) is { } scope ? _registry.LoadGrammar(scope) : null;

    /// <summary>The coloured parts among <paramref name="tokens" />, neighbours of one colour joined.</summary>
    private static List<CodeSpan> SpansOf(IToken[] tokens, int length)
    {
        List<CodeSpan> spans = new();
        foreach (IToken token in tokens)
        {
            int end = Math.Min(token.EndIndex, length);
            if (token.StartIndex >= end || ScopeColours.Of(token.Scopes) is not { } colour)
                continue;

            if (spans.Count > 0 && spans[^1].Colour == colour && spans[^1].End == token.StartIndex)
                spans[^1] = spans[^1] with { End = end };
            else
                spans.Add(new CodeSpan(token.StartIndex, end, colour));
        }

        return spans;
    }
}
