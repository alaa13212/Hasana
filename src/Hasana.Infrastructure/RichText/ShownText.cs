using Hasana.Application.RichText;

namespace Hasana.Infrastructure.RichText;

/// <summary>A stored text as a page shows it: the Markdown to edit, empty for a reader who may not, and the HTML to read.</summary>
internal sealed record ShownText(string Markdown, string Html)
{
    /// <summary>The text as the <paramref name="version" />th writing of a description.</summary>
    public SavedDescription AsSaved(int version) => SavedDescription.From(new Writing(Markdown, Html, version));

    /// <summary>The text as what a save left standing.</summary>
    public SavedDescription AsSaved(StandingText standing) => AsSaved(standing.Version).As(standing.IsNewer);

    /// <summary>One writing of a description.</summary>
    private sealed record Writing(string Description, string DescriptionHtml, int DescriptionVersion) : IDescribedItem;
}
