namespace Hasana.Application.RichText;

/// <summary>An item as it was read, with its description.</summary>
public interface IDescribedItem
{
    /// <summary>The Markdown to edit, with names looked up for the caller.</summary>
    string Description { get; }

    /// <summary>The HTML to read.</summary>
    string DescriptionHtml { get; }

    /// <summary>Which writing of the description it is.</summary>
    int DescriptionVersion { get; }
}
