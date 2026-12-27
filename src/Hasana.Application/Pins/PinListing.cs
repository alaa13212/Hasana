using System.Linq.Expressions;
using Hasana.Application.Views;
using Hasana.Domain.Pins;

namespace Hasana.Application.Pins;

/// <summary>A Pin as the menu lists it.</summary>
public sealed record PinListing(PinSubject Subject, string Name)
{
    /// <summary>The listing of a Pin, as the database reads it.</summary>
    public static readonly Expression<Func<Pin, PinListing>> FROM_PIN = pin =>
        new PinListing(new PinSubject(pin.ProjectId != null ? PinKind.Project : pin.PortfolioId != null ? PinKind.Portfolio : pin.TeamId != null ? PinKind.Team : PinKind.SavedView,
                pin.ProjectId ?? pin.PortfolioId ?? pin.TeamId ?? pin.SavedViewId!.Value),
            pin.Project!.Name ?? pin.Portfolio!.Name ?? pin.Team!.Name ?? pin.SavedView!.Name)
        {
            ViewOf = pin.SavedView == null ? null : new SavedViewTarget { Page = pin.SavedView.Page, ProjectId = pin.SavedView.ProjectId, TeamId = pin.SavedView.TeamId },
            PlaceName = pin.SavedView!.Project!.Name ?? pin.SavedView!.Team!.Name,
            IsPutAway = pin.Project != null && pin.Project.IsArchived,
        };

    /// <summary>The page a named view belongs to; null for anything else.</summary>
    public SavedViewTarget? ViewOf { get; init; }

    /// <summary>The name of the project or team a named view belongs to; null for anything else.</summary>
    public string? PlaceName { get; init; }

    /// <summary>Whether the menu leaves the Pin out, its project being archived.</summary>
    public bool IsPutAway { get; init; }

    /// <summary>The listing of <paramref name="subject" />, a project, portfolio or team, while it is being pinned.</summary>
    public static PinListing BeingPinned(PinSubject subject, string name) => new(subject, name);

    /// <summary>The listing of <paramref name="view" />, a named view of <paramref name="page" />, while it is being pinned.</summary>
    public static PinListing BeingPinned(SavedViewSummary view, SavedViewTarget page) => new(new PinSubject(PinKind.SavedView, view.Id), view.Name) { ViewOf = page };
}
