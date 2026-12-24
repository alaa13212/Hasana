using TextMateSharp.Grammars;
using TextMateSharp.Registry;

namespace Hasana.Infrastructure.Highlighting;

/// <summary>Finds the coloured parts of code; used by one thread at a time.</summary>
internal sealed class CodeHighlighter
{
    /// <summary>The longest line that gets colours.</summary>
    private const int MAX_LINE_LENGTH = 2_000;

    /// <summary>How deep the parts of code may nest before it stays without colours.</summary>
    private const int MAX_DEPTH = 1_000;

    /// <summary>How many coloured parts a text may have before it stays without colours.</summary>
    private const int MAX_SPANS = 200_000;

    private static readonly TimeSpan LINE_LIMIT = TimeSpan.FromMilliseconds(200);

    private readonly Registry _registry = new(new RegistryOptions(ThemeName.LightPlus));

    /// <summary>Makes ready the colours of <paramref name="languages" />, as far as they have any.</summary>
    public void Load(IEnumerable<string> languages)
    {
        foreach (string language in languages)
            GrammarOf(language)?.TokenizeLine(string.Empty);
    }

    /// <summary>
    ///     The coloured parts of each of <paramref name="lines" /> of code in <paramref name="language" />; null when that has no colours or the
    ///     code is too tangled for them.
    /// </summary>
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

            ITokenizeLineResult result = grammar.TokenizeLine(line, state, LINE_LIMIT);
            state = result.RuleStack;
            List<CodeSpan> spans = SpansOf(result.Tokens, line.Length);
            count += spans.Count;
            if (count > MAX_SPANS || state is StateStack { Depth: > MAX_DEPTH })
                return null;

            read.Add(spans);
        }

        return read;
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
