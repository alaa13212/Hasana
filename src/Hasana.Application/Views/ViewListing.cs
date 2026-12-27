using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>A view as the view menu lists it.</summary>
/// <param name="IsDefault">Whether it is the default of the page.</param>
public sealed record ViewListing(long Id, string Name, bool IsDefault)
{
    /// <summary>The listing of the view <paramref name="shown" />, as a page shows it.</summary>
    public static ViewListing Of(SavedViewSummary shown) => new(shown.Id, shown.Name, shown.IsDefault);

    /// <summary>The listing of a view that is the default, or not when not <paramref name="isDefault" />.</summary>
    public ViewListing AsDefault(bool isDefault) => this with { IsDefault = isDefault };

    /// <summary>The listing of <paramref name="view" />.</summary>
    public static ViewListing From(SavedView view) => new(view.Id, view.Name, view.IsDefault);
}
