using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Application.RichText;

/// <summary>How deep the parts of a document may stand inside each other.</summary>
internal static class NestingLimit
{
    /// <summary>The most levels of blocks, and of formatting within them, together.</summary>
    private const int MAX_DEPTH = 100;

    /// <summary>Whether a part of <paramref name="document" /> stands deeper than <see cref="MAX_DEPTH" />.</summary>
    public static bool IsOver(MarkdownDocument document, ParseWork work)
    {
        Stack<Level> levels = new([new Level(document, 0)]);
        while (levels.TryPop(out Level level))
        {
            work.Check();
            if (level.Depth > MAX_DEPTH)
                return true;

            foreach (MarkdownObject inner in ContainersIn(level.Container))
                levels.Push(new Level(inner, level.Depth + 1));
        }

        return false;
    }

    /// <summary>Whether <paramref name="container" /> stands deeper than <see cref="MAX_DEPTH" /> in the document it is read into.</summary>
    public static bool IsOver(ContainerBlock? container)
    {
        int depth = 0;
        for (ContainerBlock? outer = container?.Parent; outer is not null; outer = outer.Parent)
            depth++;

        return depth > MAX_DEPTH;
    }

    /// <summary>The parts directly in <paramref name="container" /> that hold parts of their own.</summary>
    private static IEnumerable<MarkdownObject> ContainersIn(MarkdownObject container) => container switch
    {
        ContainerBlock blocks => blocks.Where(block => block is ContainerBlock or LeafBlock { Inline: not null }),
        LeafBlock { Inline: { } line } => line.OfType<ContainerInline>(),
        ContainerInline inlines => inlines.OfType<ContainerInline>(),
        _ => [],
    };

    /// <summary>A part that holds others, and how many parts it stands in.</summary>
    private readonly record struct Level(MarkdownObject Container, int Depth);
}
