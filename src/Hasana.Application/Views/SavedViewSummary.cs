using Hasana.Application.Filtering;
using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>A saved view of a page.</summary>
/// <param name="IsDefault">Whether it is the default of the page.</param>
public sealed record SavedViewSummary(long Id, string Name, bool IsDefault, SavedViewSettings Settings)
{
    /// <summary>The summary of <paramref name="view" />, its conditions as <paramref name="where" />.</summary>
    public static SavedViewSummary From(SavedView view, FilterGroup? where) => new(view.Id, view.Name, view.IsDefault, new SavedViewSettings
    {
        Layout = view.Layout,
        CompletionFilter = view.CompletionFilter,
        WindowDays = view.WindowDays,
        Since = view.Since,
        Where = where,
        Sort = view.Sort,
        IsSortDescending = view.IsSortDescending,
        IsDoneGrouped = view.IsDoneGrouped,
        Queue = view.Queue,
    });
}
