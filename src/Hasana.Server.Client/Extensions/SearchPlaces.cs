using System.Globalization;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>Tells which project, team or Intake the page open in the browser belongs to.</summary>
public static class SearchPlaces
{
    private const string TEAMS = "teams";
    private const string INTAKE = "intake";

    /// <summary>The place of the page open in <paramref name="navigation" />, the project's page, the team's page or its Intake; null on any other page.</summary>
    public static SearchScope? PlaceOf(this NavigationManager navigation)
    {
        string[] parts = navigation.PagePath().Split('/');
        if (parts is [var root, var projectId] && "/" + root == ProjectLink.ROOT && IsId(projectId, out long project))
            return new SearchScope(SearchScopeKind.Project, project);

        if (parts is [TEAMS, var teamId] && IsId(teamId, out long team))
            return new SearchScope(SearchScopeKind.Team, team);

        return parts is [TEAMS, var intakeTeamId, INTAKE] && IsId(intakeTeamId, out long intake) ? new SearchScope(SearchScopeKind.Intake, intake) : null;
    }

    private static bool IsId(string text, out long id) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id);
}
