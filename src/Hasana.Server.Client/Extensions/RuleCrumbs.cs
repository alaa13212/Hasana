using Hasana.Application.Intake;
using Hasana.Application.MyWork;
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
    /// <summary>The way to the project of <paramref name="rules" />, to the Intake they belong to by its team, or to My Tasks.</summary>
    public static IReadOnlyList<Crumb> HolderCrumbs(this IStringLocalizer<Strings> localizer, ProjectRules rules) => rules.Holder switch
    {
        { TeamId: { } teamId } => [new Crumb(TeamPage.RouteOf(teamId), rules.HolderName, IsTyped: true), new Crumb(IntakeLink.PathOf(teamId), localizer["Intake"], IsTyped: false)],
        { IsPerson: true } => [new Crumb(MyTasksLink.PATH, localizer["MyTasks"], IsTyped: false)],
        _ => [new Crumb(ProjectsPage.ROUTE, localizer["Projects"], IsTyped: false), new Crumb(ProjectLink.PathOf(rules.Holder.ProjectId!.Value), rules.HolderName, IsTyped: true)],
    };
}
