namespace Hasana.Application.Views;

/// <summary>What looking up a shared view found.</summary>
/// <param name="View">The latest version of the view; null once it is gone or when it is not of the page.</param>
public sealed record FoundView(SavedViewSummary? View);
