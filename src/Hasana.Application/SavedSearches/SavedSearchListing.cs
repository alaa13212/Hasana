using Hasana.Domain.SavedSearches;

namespace Hasana.Application.SavedSearches;

/// <summary>A saved search as the sidebar lists it.</summary>
public sealed record SavedSearchListing(long Id, string Name)
{
    /// <summary>The listing under a new <paramref name="name" />.</summary>
    public SavedSearchListing Renamed(string name) => this with { Name = name };

    /// <summary>The listing of <paramref name="search" />.</summary>
    public static SavedSearchListing From(SavedSearch search) => new(search.Id, search.Name);
}
