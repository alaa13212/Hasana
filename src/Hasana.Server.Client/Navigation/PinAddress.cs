using Hasana.Application.Intake;
using Hasana.Application.Pins;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Domain.Pins;
using Hasana.Domain.Views;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Navigation;

/// <summary>Where Pins lead.</summary>
public static class PinAddress
{
    /// <summary>The address <paramref name="pin" /> opens.</summary>
    public static string PathOf(PinListing pin) => pin.ViewOf is null ? PagePathOf(pin) : PagePathOf(pin).WithNamedView(pin.Subject.Id);

    /// <summary>The path of the page <paramref name="pin" /> opens, without the named view.</summary>
    public static string PagePathOf(PinListing pin) => pin switch
    {
        { ViewOf: { Page: SavedViewPage.TeamCalendar, TeamId: { } teamId } } => TeamCalendarPage.PathOf(teamId),
        { ViewOf: { TeamId: { } teamId } } => IntakeLink.PathOf(teamId),
        { ViewOf: { ProjectId: { } projectId } } => ProjectLink.PathOf(projectId),
        { Subject.Kind: PinKind.Portfolio } => PortfolioLink.PathOf(pin.Subject.Id),
        { Subject.Kind: PinKind.Team } => TeamLink.PathOf(pin.Subject.Id),
        _ => ProjectLink.PathOf(pin.Subject.Id),
    };

    /// <summary>What tells <paramref name="subject" /> from every other in an element id, such as <c>team-2</c>.</summary>
    public static string KeyOf(PinSubject subject) => $"{subject.Kind.ToString().ToLowerInvariant()}-{subject.Id}";
}
