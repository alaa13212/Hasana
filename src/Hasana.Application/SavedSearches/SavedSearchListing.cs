using Hasana.Domain.SavedSearches;

namespace Hasana.Application.SavedSearches;

/// <summary>A saved search as its owner's sidebar lists it.</summary>
/// <param name="LinkKey">What the saved search's link names it by.</param>
public sealed record SavedSearchListing(long Id, string Name, Guid LinkKey)
{
    /// <summary>The listing under a new <paramref name="name" />.</summary>
    public SavedSearchListing Renamed(string name) => this with { Name = name };

    /// <summary>The listing of <paramref name="search" />.</summary>
    public static SavedSearchListing From(SavedSearch search) => new(search.Id, search.Name, search.LinkKey);
}
