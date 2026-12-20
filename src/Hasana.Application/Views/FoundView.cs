using Hasana.Application.Filtering;
using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>What looking up a named view found.</summary>
/// <param name="View">The latest version of the view; null once it is gone or when it is not of the page.</param>
public sealed record FoundView(SavedViewSummary? View)
{
    /// <summary>No view was found.</summary>
    public static FoundView None { get; } = new(View: null);

    /// <summary>The view <paramref name="view" />, shown with its filter <paramref name="where" />.</summary>
    public static FoundView From(SavedView view, FilterGroup? where) => new(SavedViewSummary.From(view, where));
}
