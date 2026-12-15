namespace Hasana.Domain.Search;

/// <summary>A row with text that search finds, which keeps the folded form of that text beside it.</summary>
public interface ISearchable
{
    /// <summary>Folds the row's current text into its search text.</summary>
    void UpdateSearchText();
}
