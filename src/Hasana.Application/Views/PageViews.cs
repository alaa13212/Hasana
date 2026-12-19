namespace Hasana.Application.Views;

/// <summary>The views of a page as its view menu lists them, the default first and then the rest by name, and whether the caller may change them.</summary>
public sealed record PageViews(IReadOnlyList<ViewListing> Views, bool CanSave);
