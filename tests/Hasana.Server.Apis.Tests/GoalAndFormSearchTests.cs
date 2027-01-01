using Hasana.Application.Agents;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.Palette;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Domain.Agents;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Goals and open Forms as results of Search, the Command palette and an agent's search.</summary>
public sealed class GoalAndFormSearchTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private static readonly GoalPeriod PERIOD = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1);

    private IGoalStatusUpdateService Updates => Cast.Workspace.Server.Api<IGoalStatusUpdateService>(Cast.Lina.Browser);

    [Fact]
    public async Task Goals_are_found_by_name_and_description_with_team_period_and_status_the_name_first_and_closed_ones_last()
    {
        long inDescription = await MakeGoalAsync("Grow signups", form => form.TeamId = Cast.ArtId);
        await Goals(Cast.Lina).DescribeAsync(new GoalDescriptionForm { GoalId = inDescription, Description = "Bring **Orion** customers back" }, Ct);
        long closed = await MakeGoalAsync("Orion abroad");
        await CloseAsync(closed);
        long open = await MakeGoalAsync("Orion at home", form => form.TeamId = Cast.ArtId);
        await Updates.PostAsync(new NewGoalStatusUpdateForm { GoalId = open, Value = GoalStatus.AtRisk, Title = "Nebula week" }, Ct);
        await MakeGoalAsync("Hire painters");

        SearchResults found = await SearchAsync(Cast.Omar, "ORION");

        Assert.Equal([open, closed, inDescription], found.Goals.Items.Select(goal => goal.Id));
        Assert.Equal(3, found.Goals.Total);
        Assert.Equal(("Art", PERIOD, (GoalStatus?)GoalStatus.AtRisk, false), (found.Goals.Items[0].TeamName, found.Goals.Items[0].Period, found.Goals.Items[0].Status, found.Goals.Items[0].IsClosed));
        Assert.Equal((null, GoalStatus.Missed, true), (found.Goals.Items[1].TeamName, found.Goals.Items[1].Status, found.Goals.Items[1].IsClosed));
        Assert.True((await SearchAsync(Cast.Omar, "nebula")).IsEmpty);
    }

    [Fact]
    public async Task A_renamed_goal_and_form_are_found_by_their_new_names_alone()
    {
        long goal = await MakeGoalAsync("Orion");
        await Goals(Cast.Lina).RenameAsync(new GoalNameForm { GoalId = goal, Name = "Nebula" }, Ct);
        long form = await OpenFormAsync("Orion request");
        await Forms.ChangeAsync(form, content => content.Name = "Nebula request");

        Assert.True((await SearchAsync(Cast.Mona, "orion")).IsEmpty);
        SearchResults found = await SearchAsync(Cast.Mona, "nebula");
        Assert.Equal((goal, form), (Assert.Single(found.Goals.Items).Id, Assert.Single(found.Forms.Items).Id));
    }

    [Fact]
    public async Task A_deleted_goal_is_not_found_until_it_is_restored()
    {
        long goal = await MakeGoalAsync("Orion");
        IDeletionService deletion = Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser);

        await Goals(Cast.Workspace.Admin).DeleteAsync(goal, Ct);
        Assert.Equal(0, (await SearchAsync(Cast.Omar, "orion")).Goals.Total);
        Assert.Empty(await PaletteAsync(Cast.Omar, "orion"));

        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Goal, Id = goal }, Ct);
        Assert.Equal([goal], (await SearchAsync(Cast.Omar, "orion")).Goals.Items.Select(found => found.Id));
    }

    [Fact]
    public async Task A_Private_goal_is_found_and_counted_only_for_those_who_may_read_it()
    {
        long secret = await MakeGoalAsync("Orion secret", form => (form.TeamId, form.Visibility) = (Cast.ArtId, ItemVisibility.Private));

        Assert.Equal(0, (await SearchAsync(Cast.Omar, "orion")).Goals.Total);
        Assert.Empty(await PaletteAsync(Cast.Omar, "orion"));
        Assert.Equal([secret], (await SearchAsync(Cast.Mona, "orion")).Goals.Items.Select(goal => goal.Id));
        Assert.Equal([secret], (await PaletteAsync(Cast.Mona, "orion")).Select(item => item.Id));
    }

    [Fact]
    public async Task An_open_form_of_a_Private_project_is_found_by_everyone_while_offered_and_otherwise_by_its_readers_without_the_project()
    {
        long project = await Cast.Mona.CreateProjectAsync("Nebula plans", (Cast.ArtId, ItemVisibility.Private));
        long form = await OpenFormAsync("Orion request", project);

        Assert.Equal(0, (await SearchAsync(Cast.Omar, "orion")).Forms.Total);
        Assert.Empty(await PaletteAsync(Cast.Omar, "orion"));
        Assert.Equal([form], (await SearchAsync(Cast.Mona, "orion")).Forms.Items.Select(found => found.Id));

        await Forms.Of(Cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = form, IsOffered = true }, Ct);

        SearchResults offered = await SearchAsync(Cast.Omar, "orion");
        Guid key = await Forms.KeyAsync(form);
        Assert.Equal(new FormResult(form, "Orion request", "Art", key), Assert.Single(offered.Forms.Items));
        Assert.Equal(1, offered.Forms.Total);
        Assert.Equal([new PaletteItem { Kind = PaletteKind.Form, Id = form, Name = "Orion request", Place = "Art", LinkKey = key, Match = NameMatch.Start }], await PaletteAsync(Cast.Omar, "orion"));
        Assert.True((await SearchAsync(Cast.Omar, "nebula")).IsEmpty);
    }

    [Fact]
    public async Task A_form_is_found_by_its_name_alone_and_never_while_it_or_its_project_takes_no_answers()
    {
        long form = await OpenFormAsync("Orion request");
        await Forms.ChangeAsync(form, content => content.Introduction = "For nebula work");
        await Forms.Of(Cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = form, IsOffered = true }, Ct);
        await AssertFindsFormAsync(true);
        Assert.True((await SearchAsync(Cast.Mona, "nebula")).IsEmpty);

        await Forms.SetAudienceAsync(form, FormAudience.Nobody);
        await AssertFindsFormAsync(false);
        await Forms.SetAudienceAsync(form, FormAudience.Organisation);
        await AssertFindsFormAsync(true);

        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = Cast.ProjectId, IsArchived = true }, Ct);
        await AssertFindsFormAsync(false);
        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = Cast.ProjectId }, Ct);
        await AssertFindsFormAsync(true);

        await Cast.Workspace.Server.Api<IStatusUpdateService>(Cast.Mona.Browser).PostAsync(
            new NewStatusUpdateForm { ProjectId = Cast.ProjectId, Value = StatusUpdateValue.Complete, Title = "Done", CurrentProgress = "Shipped" }, Ct);
        await AssertFindsFormAsync(false);
    }

    [Fact]
    public async Task Naming_a_kind_pages_through_it_alone_and_a_filter_or_a_scope_shows_neither()
    {
        for (int number = 1; number <= 7; number++)
            await MakeGoalAsync($"Orion {number}");

        for (int number = 1; number <= 6; number++)
            await OpenFormAsync($"Orion {number}");

        SearchResults preview = await SearchAsync(Cast.Mona, "orion");
        SearchResults goals = await SearchAsync(Cast.Mona, new SearchForm { Text = "orion", Kind = SearchKind.Goal, Offset = 5, Count = 5 });
        SearchResults forms = await SearchAsync(Cast.Mona, new SearchForm { Text = "orion", Kind = SearchKind.Form, Offset = 1, Count = 2 });
        SearchResults filtered = await SearchAsync(Cast.Mona, new SearchForm { Text = "orion", Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [Cast.ProjectId.ToString()] }] } });
        SearchResults scoped = await SearchAsync(Cast.Mona, new SearchForm { Text = "orion", Scope = new SearchScope(SearchScopeKind.Project, Cast.ProjectId) });

        Assert.Equal((SearchForm.PREVIEW_COUNT, 7, SearchForm.PREVIEW_COUNT, 6), (preview.Goals.Items.Count, preview.Goals.Total, preview.Forms.Items.Count, preview.Forms.Total));
        Assert.Equal(["Orion 6", "Orion 7"], goals.Goals.Items.Select(goal => goal.Name));
        Assert.Equal((7, 0), (goals.Goals.Total, goals.Forms.Total));
        Assert.Equal(["Orion 2", "Orion 3"], forms.Forms.Items.Select(form => form.Name));
        Assert.Equal((0, 6), (forms.Goals.Total, forms.Forms.Total));
        Assert.True(filtered.IsEmpty);
        Assert.True(scoped.IsEmpty);
    }

    [Fact]
    public async Task Arabic_words_are_found_with_and_without_what_is_attached_to_them()
    {
        long goal = await MakeGoalAsync("تحسين المبيعات");
        long form = await OpenFormAsync("طلب لافتة");

        Assert.Equal([goal], (await SearchAsync(Cast.Mona, "مبيعات")).Goals.Items.Select(found => found.Id));
        Assert.Equal([form], (await SearchAsync(Cast.Mona, "اللافتة")).Forms.Items.Select(found => found.Id));
        Assert.Equal([goal], (await PaletteAsync(Cast.Mona, "والمبيعات")).Select(item => item.Id));
        Assert.Equal([form], (await PaletteAsync(Cast.Mona, "اللافتة")).Select(item => item.Id));
    }

    [Fact]
    public async Task The_palette_finds_a_goal_by_name_alone_with_its_team_the_best_match_first_though_it_is_closed()
    {
        long described = await MakeGoalAsync("Grow signups");
        await Goals(Cast.Lina).DescribeAsync(new GoalDescriptionForm { GoalId = described, Description = "Orion" }, Ct);
        long closed = await MakeGoalAsync("Orion");
        await CloseAsync(closed);
        long open = await MakeGoalAsync("Reach Orion", form => form.TeamId = Cast.ArtId);

        Assert.Equal(
        [
            new PaletteItem { Kind = PaletteKind.Goal, Id = closed, Name = "Orion", IsClosed = true, Match = NameMatch.Whole },
            new PaletteItem { Kind = PaletteKind.Goal, Id = open, Name = "Reach Orion", Place = "Art", Match = NameMatch.Word },
        ], await PaletteAsync(Cast.Omar, "orion"));
    }

    [Fact]
    public async Task An_agents_search_returns_goals_and_forms_as_its_person_finds_them()
    {
        long goal = await MakeGoalAsync("Orion abroad");
        await MakeGoalAsync("Orion secret", form => (form.TeamId, form.Visibility) = (Cast.ArtId, ItemVisibility.Private));
        long project = await Cast.Mona.CreateProjectAsync("Nebula plans", (Cast.ArtId, ItemVisibility.Private));
        long offered = await OpenFormAsync("Orion request", project);
        await Forms.Of(Cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = offered, IsOffered = true }, Ct);
        await OpenFormAsync("Orion internal", project);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Omar.Browser, AgentAccess.ReadOnly)).AccessToken);

        AgentSearchResults found = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = "orion" } });
        AgentSearchResults paged = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = "orion", kind = "Goal" } });

        Assert.Equal(new AgentGoal(goal, "Orion abroad", null, PERIOD, null, false), Assert.Single(found.Goals.Items));
        Assert.Equal(new AgentForm(offered, "Orion request", "Art"), Assert.Single(found.Forms.Items));
        Assert.Equal((1, 1), (found.Goals.Total, found.Forms.Total));
        Assert.Equal([goal], paged.Goals.Items.Select(item => item.Id));
        Assert.Empty(paged.Forms.Items);
    }

    private IGoalService Goals(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IGoalService>(member.Browser);

    /// <summary>Has Lina make a Public Organisation goal, changed as <paramref name="change" /> does.</summary>
    private Task<long> MakeGoalAsync(string name, Action<NewGoalForm>? change = null)
    {
        NewGoalForm form = new() { Name = name, Period = PERIOD };
        change?.Invoke(form);
        return Goals(Cast.Lina).CreateGoalAsync(form, Ct);
    }

    private Task CloseAsync(long goalId) => Updates.CloseAsync(new GoalClosingForm { GoalId = goalId, Result = GoalStatus.Missed }, Ct);

    private Task<long> OpenFormAsync(string name, long? projectId = null) => Forms.OpenAsync(content => content.Name = name, projectId);

    private async Task AssertFindsFormAsync(bool isFound)
    {
        foreach (TestWorkspace.Member member in new[] { Cast.Dina, Cast.Omar })
        {
            Assert.Equal(isFound ? 1 : 0, (await SearchAsync(member, "orion")).Forms.Total);
            Assert.Equal(isFound ? 1 : 0, (await PaletteAsync(member, "orion")).Count);
        }
    }

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, string text) => SearchAsync(member, new SearchForm { Text = text });

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, SearchForm form) => Cast.Workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(form, Ct);

    private Task<IReadOnlyList<PaletteItem>> PaletteAsync(TestWorkspace.Member member, string text) =>
        Cast.Workspace.Server.Api<IPaletteService>(member.Browser).FindAsync(new PaletteForm { Text = text }, Ct);
}
