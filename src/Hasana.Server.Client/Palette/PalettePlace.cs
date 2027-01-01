using Hasana.Application.Search;

namespace Hasana.Server.Client.Palette;

/// <summary>The place of the page under the search box, whose results are listed on their own, and what it is called.</summary>
public sealed record PalettePlace(SearchScope Scope, string Name);
