namespace Hasana.Infrastructure.Import;

/// <summary>A paragraph, heading, list, quote or other block of a text in Markdown.</summary>
internal readonly record struct FormattedBlock(string Markdown)
{
    /// <summary>What follows the number of an item, or stands before one without a number; null for anything but a list.</summary>
    public char? ListMark { get; init; }

    /// <summary>Whether Markdown reads it as a block of its own right under a line of words.</summary>
    public bool CanStandUnderWords { get; init; }

    /// <summary>The Markdown with <paramref name="indent" /> before each line but the first and the empty ones.</summary>
    public string IndentedBy(string indent) => string.Join('\n', Markdown.Split('\n').Select((line, index) => index == 0 || line.Length == 0 ? line : indent + line));
}
