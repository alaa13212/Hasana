namespace Hasana.Application.RichText;

/// <summary>A description as it was saved: the Markdown to edit, with names looked up for the caller, the HTML to read, and which writing of it this is.</summary>
public sealed record SavedDescription(string Description, string DescriptionHtml, int Version);
