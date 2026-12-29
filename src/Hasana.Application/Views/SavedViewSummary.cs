using System.Text.Json.Serialization;
using Hasana.Application.Filtering;
using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>A saved view of a page.</summary>
/// <param name="IsDefault">Whether it is the default of the page.</param>
public sealed record SavedViewSummary(long Id, string Name, bool IsDefault, SavedViewSettings Settings)
{
    /// <summary>Whether the view is still being saved.</summary>
    [JsonIgnore]
    public bool IsBeingSaved => Id < 0;

    /// <summary>Whether a person gave the view its name, which nobody does for a page's default as it is first saved.</summary>
    [JsonIgnore]
    public bool IsNamed => !SavedView.IsDefaultName(Name);

    /// <summary>A view of <paramref name="settings" /> that is still being saved under <paramref name="name" />, with an id below zero.</summary>
    public static SavedViewSummary BeingSaved(string name, SavedViewSettings settings) => new(-1, name, false, settings);

    /// <summary>The summary of <paramref name="view" />, its conditions as <paramref name="where" />.</summary>
    public static SavedViewSummary From(SavedView view, FilterGroup? where) => new(view.Id, view.Name, view.IsDefault, SavedViewSettings.From(view, where));

    /// <summary>The view under another <paramref name="name" />.</summary>
    public SavedViewSummary Renamed(string name) => this with { Name = name };

    /// <summary>The view holding <paramref name="settings" /> instead.</summary>
    public SavedViewSummary Holding(SavedViewSettings settings) => this with { Settings = settings };

    /// <summary>The view as the default of its page, or not when not <paramref name="isDefault" />.</summary>
    public SavedViewSummary AsDefault(bool isDefault) => this with { IsDefault = isDefault };
}
