namespace Hasana.Domain.Search;

/// <summary>A row with text that search finds, which keeps the folded form of that text beside it.</summary>
public interface ISearchable
{
    /// <summary>The folded text of the row that search looks in.</summary>
    string SearchText { get; }

    /// <summary>Folds the row's current text into its search text, reading its Markdown fields through <paramref name="markdown" />.</summary>
    void UpdateSearchText(IMarkdownText markdown);
}
