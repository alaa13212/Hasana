using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Palette;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>One thing a person without work can begin with on their Home page, and what it is for.</summary>
public sealed record HomeStep(string Key, IconName Icon, string Name, string Hint)
{
    private const string CREATE_TASK = "CreateTask";
    private const string CREATE_PROJECT = "CreateProject";

    /// <summary>The address the step opens; null for an action.</summary>
    public string? Href { get; private init; }

    /// <summary>What a step with no address does.</summary>
    public Func<Task> ActAsync { get; private init; } = () => Task.CompletedTask;

    /// <summary>The steps that <paramref name="facts" /> leave a person, those that begin work first.</summary>
    public static IReadOnlyList<HomeStep> ListOf(HomeStartFacts facts, IStringLocalizer<Strings> localizer)
    {
        List<HomeStep> steps = [];
        foreach (PaletteEntry create in facts.Creates.Where(entry => entry.Key is CREATE_TASK or CREATE_PROJECT))
        {
            string hintKey = create.Key == CREATE_TASK ? "HomeStartTask" : "HomeStartProject";
            steps.Add(new HomeStep(create.Key, create.Icon, create.Names[0], localizer[hintKey]) { Href = create.Href, ActAsync = create.ActAsync });
        }

        bool isInTeam = steps.Count > 0;
        if (facts.IsAdmin && !isInTeam)
            steps.Add(new HomeStep("teams", IconName.Teams, localizer["HomeStartTeams"], localizer["HomeStartTeamsHint"]) { Href = TeamsPage.ROUTE });

        if (facts.IsAdmin)
            steps.Add(new HomeStep("invite", IconName.Invite, localizer["InvitePeople"], localizer["HomeStartInvite"]) { Href = InvitesPage.ROUTE });

        if (!facts.IsAdmin && !isInTeam)
            steps.Add(new HomeStep("teams", IconName.Teams, localizer["HomeStartSeeTeams"], localizer["HomeStartSeeTeamsHint"]) { Href = TeamsPage.ROUTE });

        if (!isInTeam)
            steps.Add(new HomeStep("projects", IconName.Projects, localizer["HomeStartSeeProjects"], localizer["HomeStartSeeProjectsHint"]) { Href = ProjectsPage.ROUTE });

        if (facts.HasForms)
            steps.Add(new HomeStep("request", IconName.File, localizer["RequestWork"], localizer["HomeStartRequest"]) { Href = RequestWorkPage.ROUTE });

        return steps;
    }
}
