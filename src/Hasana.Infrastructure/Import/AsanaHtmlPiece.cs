namespace Hasana.Infrastructure.Import;

/// <summary>A piece of the rich text Asana keeps: words, or a link with its words, its address and the Asana user it mentions, null for any other link.</summary>
internal readonly record struct AsanaHtmlPiece(string Words, string? Address, AsanaPerson? Mentioned)
{
    private const string LINK = "a";

    /// <summary>The pieces of <paramref name="html" />, in order; none for no text.</summary>
    public static IReadOnlyList<AsanaHtmlPiece> ListOf(string? html) => AsanaHtmlNode.ListOf(html).SelectMany(PiecesOf).ToList();

    private static IEnumerable<AsanaHtmlPiece> PiecesOf(AsanaHtmlNode node)
    {
        if (node.Tag == LINK)
            return [new AsanaHtmlPiece(node.Words, node.Address, node.Mentioned)];

        return node.Tag.Length == 0 ? [new AsanaHtmlPiece(node.Words, null, null)] : node.Children.SelectMany(PiecesOf);
    }
}
