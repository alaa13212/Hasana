using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>A view as the view menu lists it.</summary>
/// <param name="IsDefault">Whether it is the default of the page.</param>
public sealed record ViewListing(long Id, string Name, bool IsDefault)
{
    /// <summary>The listing of <paramref name="view" />.</summary>
    public static ViewListing From(SavedView view) => new(view.Id, view.Name, view.IsDefault);
}
