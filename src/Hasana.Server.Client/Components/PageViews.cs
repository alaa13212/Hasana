using Hasana.Application.Views;
using Hasana.Domain.Views;

namespace Hasana.Server.Client.Components;

/// <summary>The saved views a page goes by: its default, null while that is not read, and the named view it shows, null for none.</summary>
public sealed record PageViews(PageDefault? Default, SavedViewSummary? Active)
{
    /// <summary>What the page is compared with to tell whether it changed.</summary>
    public SavedViewSettings Baseline => Active?.Settings ?? Default?.View?.Settings ?? new SavedViewSettings();

    /// <summary>The default that a person named, while the page shows no view picked by its name; null for none.</summary>
    public SavedViewSummary? NamedDefault => Active is null && Default?.View is { IsNamed: true } view ? view : null;

    /// <summary>Whether <paramref name="current" />, what the page holds, is something else than its views hold.</summary>
    public bool IsChangedBy(SavedViewSettings current) => (Default is not null || Active is not null) && !Baseline.IsSameAs(current);

    /// <summary>Whether these are the views <paramref name="read" /> holds, each as it was read.</summary>
    public bool IsOf(PageViews? read) => read is not null && ReferenceEquals(Default, read.Default) && ReferenceEquals(Active, read.Active);

    /// <summary>The views once the page saves <paramref name="settings" /> as the view it shows, or as its default when it shows none, which then takes the place of one that a person named.</summary>
    public PageViews Saved(SavedViewSettings settings) => Active is { } active
        ? Showing(active.Holding(settings))
        : this with { Default = Default?.Being(Default.View is { IsNamed: false } view ? view.Holding(settings) : SavedViewSummary.BeingSaved(SavedView.DEFAULT_NAME, settings).AsDefault(true)) };

    /// <summary>The views once the page saves <paramref name="settings" /> into its default, whatever its name.</summary>
    public PageViews DefaultUpdated(SavedViewSettings settings) => this with { Default = Default?.Being(Default.View?.Holding(settings)) };

    /// <summary>The views once the page shows <paramref name="view" />, which is the default too when it was; none for null.</summary>
    public PageViews Showing(SavedViewSummary? view)
    {
        bool isDefault = Active is { } active && Default?.View?.Id == active.Id;
        return new PageViews(isDefault ? Default!.Being(view) : Default, view);
    }

    /// <summary>The views once the one the page shows is its default.</summary>
    public PageViews MadeDefault() => Active is { } active ? new PageViews(Default?.Being(active.AsDefault(true)), active.AsDefault(true)) : this;
}
