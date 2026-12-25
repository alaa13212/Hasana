using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.Rules;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What stands above the pages of Rules.</summary>
public static class RuleCrumbs
{
    /// <summary>The way to the project of <paramref name="rules" />, or to the Intake they belong to by its team.</summary>
    public static IReadOnlyList<Crumb> HolderCrumbs(this IStringLocalizer<Strings> localizer, ProjectRules rules) => rules.Holder.TeamId is { } teamId
        ? [new Crumb(TeamPage.RouteOf(teamId), rules.HolderName, IsTyped: true), new Crumb(IntakeLink.PathOf(teamId), localizer["Intake"], IsTyped: false)]
        : [new Crumb(ProjectsPage.ROUTE, localizer["Projects"], IsTyped: false), new Crumb(ProjectLink.PathOf(rules.Holder.ProjectId!.Value), rules.HolderName, IsTyped: true)];
}
