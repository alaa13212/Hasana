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

    private static readonly TimeSpan LINE_LIMIT = TimeSpan.FromMilliseconds(200);

    private readonly Registry _registry = new(new RegistryOptions(ThemeName.LightPlus));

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

            ITokenizeLineResult result = ReadLine(grammar, line, state);
            state = result.RuleStack;
            List<CodeSpan> spans = SpansOf(result.Tokens, line.Length);
            count += spans.Count;
            if (count > MAX_SPANS || state is StateStack { Depth: > MAX_DEPTH })
                return null;

            read.Add(spans);
        }

        return read;
    }

    /// <summary>The parts of <paramref name="line" />, read a second time when the first ran out of time, as the first use of a grammar can.</summary>
    private static ITokenizeLineResult ReadLine(IGrammar grammar, string line, IStateStack? state)
    {
        ITokenizeLineResult result = grammar.TokenizeLine(line, state, LINE_LIMIT);
        return result.StoppedEarly ? grammar.TokenizeLine(line, state, LINE_LIMIT) : result;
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
