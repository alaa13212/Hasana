using Hasana.Application.Agents;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SavedSearches;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Agents;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>Searching projects by their kind, team, dates, lateness, completion, latest Status update and Project owner through the Tasks | Projects switch.</summary>
public sealed class ProjectFilterTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2027, 3, 10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private long _engineering;
    private TestWorkspace.Member _hadi = null!;
    private long _spring;
    private long _chores;
    private long _engine;
    private long _secret;

    /// <summary>
    ///     Art owns Spring release (a Delivery project Mona owns), the Chores backlog nobody owns and the private Secret plans Sami owns; Engineering, where Hadi works, owns Engine rewrite,
    ///     which nobody owns.
    /// </summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _engineering = await _cast.Workspace.CreateTeamAsync("Engineering");
        _hadi = await _cast.Workspace.AddPersonToAsync("Hadi Salem", (_engineering, TeamRole.Member));
        _spring = _cast.ProjectId;
        await Projects(_cast.Mona).SetOwnerAsync(new ProjectOwnerForm { ProjectId = _spring, PersonId = _cast.Mona.Id }, Ct);
        _chores = await _cast.Mona.CreateBacklogAsync("Chores", _cast.ArtId);
        _secret = await _cast.Mona.CreateProjectAsync("Secret plans", (_cast.ArtId, ItemVisibility.Private));
        await Projects(_cast.Mona).SetOwnerAsync(new ProjectOwnerForm { ProjectId = _chores, PersonId = null }, Ct);
        await Projects(_cast.Mona).SetOwnerAsync(new ProjectOwnerForm { ProjectId = _secret, PersonId = _cast.Sami.Id }, Ct);
        _engine = await _hadi.CreateProjectAsync("Engine rewrite", _engineering);
        await Projects(_hadi).SetOwnerAsync(new ProjectOwnerForm { ProjectId = _engine, PersonId = null }, Ct);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_filter_of_projects_lists_only_the_projects_the_searcher_may_read_and_no_words_are_needed()
    {
        SearchResults all = await SearchAsync(_hadi, Projects());
        SearchResults mine = await SearchAsync(_cast.Mona, Projects());
        SearchResults named = await FindAsync(_cast.Mona, new SearchForm { Text = "engine", Where = Projects() });

        Assert.Equal(Sorted(_spring, _chores, _engine), Ids(all));
        Assert.Equal(Sorted(_spring, _chores, _engine, _secret), Ids(mine));
        Assert.Equal([_engine], Ids(named));
        Assert.Equal(0, all.Tasks.Total + all.Teams.Total + all.People.Total + all.RecordedDecisions.Total);
    }

    [Fact]
    public async Task Kind_team_and_Project_owner_narrow_the_projects_me_meaning_the_searcher_and_their_teams()
    {
        Assert.Equal([_chores], Ids(await SearchAsync(_cast.Mona, Projects(Is(FilterField.ProjectKind, nameof(ProjectKind.Backlog))))));
        Assert.Equal([_engine], Ids(await SearchAsync(_cast.Mona, Projects(Is(FilterField.ProjectTeam, _engineering.ToString())))));
        Assert.Equal(Sorted(_spring, _chores, _secret), Ids(await SearchAsync(_cast.Mona, Projects(Is(FilterField.ProjectTeam, FilterValues.ME)))));
        Assert.Equal([_spring], Ids(await SearchAsync(_cast.Mona, Projects(Is(FilterField.ProjectOwner, FilterValues.ME)))));
        Assert.Equal(Sorted(_chores, _engine), Ids(await SearchAsync(_hadi, Projects(new FilterCondition { Field = FilterField.ProjectOwner, Operator = FilterOperator.Is, HasNone = true }))));
        Assert.Equal([_engine], Ids(await SearchAsync(_hadi, Projects(Is(FilterField.ProjectKind, nameof(ProjectKind.Delivery)), Owned(FilterOperator.IsNot, _cast.Mona.Id)))));
    }

    [Fact]
    public async Task A_name_narrows_to_the_projects_with_every_word_in_it_or_to_the_others()
    {
        Assert.Equal([_spring], Ids(await SearchAsync(_cast.Mona, Projects(Named(FilterOperator.Contains, "RELEASE spr")))));
        Assert.Empty(Ids(await SearchAsync(_cast.Mona, Projects(Named(FilterOperator.Contains, "spring chores")))));
        Assert.Equal(Sorted(_chores, _engine), Ids(await SearchAsync(_hadi, Projects(Named(FilterOperator.DoesNotContain, "spring")))));
    }

    [Fact]
    public async Task Start_date_and_Target_finish_take_the_date_comparisons_and_relative_days_and_late_means_open_and_past_its_Target_finish()
    {
        await SetDatesAsync(_spring, (TODAY.AddDays(-20), TODAY.AddDays(-1)));
        await SetDatesAsync(_engine, (TODAY, TODAY.AddDays(30)));

        Assert.Equal([_spring], Ids(await SearchAsync(_hadi, Projects(Dated(FilterField.ProjectStartDate, (FilterOperator.Before, new FilterDate { Kind = RelativeDay.Today }))))));
        Assert.Equal([_engine], Ids(await SearchAsync(_hadi, Projects(Dated(FilterField.ProjectStartDate, (FilterOperator.Is, new FilterDate { Kind = RelativeDay.Today }))))));
        Assert.Equal([_engine], Ids(await SearchAsync(_hadi, Projects(Dated(FilterField.TargetFinish, (FilterOperator.OnOrAfter, new FilterDate { Kind = RelativeDay.DaysAhead, Count = 30 }))))));
        Assert.Equal([_chores], Ids(await SearchAsync(_hadi, Projects(new FilterCondition { Field = FilterField.TargetFinish, Operator = FilterOperator.IsEmpty }))));
        Assert.Equal([_spring], Ids(await SearchAsync(_hadi, Projects(Flag(FilterField.ProjectLate, isNo: false)))));

        await PostStatusAsync(_cast.Mona, (_spring, StatusUpdateValue.Complete));

        Assert.Empty(Ids(await SearchAsync(_hadi, Projects(Flag(FilterField.ProjectLate, isNo: false)))));
        Assert.Equal([_spring], Ids(await SearchAsync(_hadi, Projects(Flag(FilterField.ProjectCompleted, isNo: false)))));
        Assert.Equal(Sorted(_chores, _engine), Ids(await SearchAsync(_hadi, Projects(Flag(FilterField.ProjectCompleted, isNo: true)))));
    }

    [Fact]
    public async Task Status_tests_the_latest_Status_update_or_none_yet()
    {
        await PostStatusAsync(_cast.Mona, (_spring, StatusUpdateValue.OnTrack));
        await PostStatusAsync(_cast.Mona, (_spring, StatusUpdateValue.AtRisk));
        await PostStatusAsync(_hadi, (_engine, StatusUpdateValue.OnTrack));

        Assert.Equal([_spring], Ids(await SearchAsync(_hadi, Projects(Is(FilterField.ProjectStatus, nameof(StatusUpdateValue.AtRisk))))));
        Assert.Equal([_engine], Ids(await SearchAsync(_hadi, Projects(Is(FilterField.ProjectStatus, nameof(StatusUpdateValue.OnTrack))))));
        Assert.Equal([_chores], Ids(await SearchAsync(_hadi, Projects(new FilterCondition { Field = FilterField.ProjectStatus, Operator = FilterOperator.Is, HasNone = true }))));
    }

    [Fact]
    public async Task Typed_operators_switch_to_projects_and_mean_the_project_condition_of_the_same_name()
    {
        await SetDatesAsync(_spring, (TODAY.AddDays(-20), TODAY.AddDays(-1)));

        Assert.Equal([_spring], Ids(await FindAsync(_hadi, new SearchForm { Text = "find:projects is:late" })));
        Assert.Equal([_engine], Ids(await FindAsync(_hadi, new SearchForm { Text = "find:projects team:me" })));
        Assert.Equal([_chores], Ids(await FindAsync(_hadi, new SearchForm { Text = "find:projects kind:backlog" })));
        Assert.Equal([_spring], Ids(await FindAsync(_hadi, new SearchForm { Text = "find:projects status:none is:open release" })));
        Assert.Equal([_spring], Ids(await FindAsync(_hadi, new SearchForm { Text = "finish:yesterday", Where = Projects() })));
    }

    [Fact]
    public async Task Task_and_project_conditions_never_mix_and_only_a_search_takes_a_filter_of_projects()
    {
        FilterGroup mixed = Projects(Is(FilterField.Assignee, FilterValues.ME));
        FilterGroup projectsInTasks = new() { Conditions = [Is(FilterField.ProjectKind, nameof(ProjectKind.Backlog))] };
        NewViewForm view = new() { Name = "Late", Target = new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = _spring }, Settings = new SavedViewSettings { Where = Projects() } };

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => SearchAsync(_cast.Mona, mixed));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => SearchAsync(_cast.Mona, projectsInTasks));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => _cast.Workspace.Server.Api<ISavedViewService>(_cast.Mona.Browser).CreateViewAsync(view, Ct));
    }

    [Fact]
    public async Task Saved_searches_and_the_agent_s_search_carry_the_filter_of_projects_through_the_search_link_and_older_links_open_as_before()
    {
        FilterGroup backlogs = Projects(Is(FilterField.ProjectKind, nameof(ProjectKind.Backlog)));
        string link = SearchAddress.Write(new SearchQuery(string.Empty, backlogs));
        ISavedSearchService searches = _cast.Workspace.Server.Api<ISavedSearchService>(_cast.Mona.Browser);
        SavedSearchListing saved = await searches.SaveSearchAsync(new NewSavedSearchForm { Name = "Backlogs", Content = SavedSearchContent.From(SearchAddress.Read(new Uri($"http://h{link}").Query)) }, Ct);
        SearchQuery reopened = (await searches.GetSavedSearchAsync(saved.LinkKey, Ct)).Search!.Search;
        await using McpClient agent = await _cast.Workspace.Server.Agents.OpenMcpAsync((await _cast.Workspace.Server.Agents.ConnectAsync(_cast.Mona.Browser, AgentAccess.ReadOnly)).AccessToken);
        AgentSearchResults byLink = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = link[(link.IndexOf('?') + 1)..] } });
        AgentSearchResults typed = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = "find:projects kind:backlog" } });
        long poster = await _cast.Mona.QuickAddAsync(_spring, "Poster");
        SearchQuery older = SearchAddress.Read("?q=poster&filter=%7B%22conditions%22%3A%5B%7B%22field%22%3A%22Name%22%2C%22operator%22%3A%22Contains%22%2C%22values%22%3A%5B%22poster%22%5D%7D%5D%7D");

        Assert.True(reopened.IsProjectsOnly);
        Assert.Equal([_chores], Ids(await SearchAsync(_cast.Mona, reopened.Where)));
        Assert.Equal([_chores], byLink.Projects.Items.Select(project => project.Id));
        Assert.Equal([_chores], typed.Projects.Items.Select(project => project.Id));
        Assert.Empty(typed.Tasks.Items);
        Assert.True(older.IsTasksOnly);
        Assert.Equal([poster], (await FindAsync(_cast.Mona, new SearchForm { Text = older.Text, Where = older.Where })).Tasks.Items.Select(task => task.Id));
    }

    [Fact]
    public async Task The_agent_s_task_lists_list_no_tasks_by_a_filter_of_projects_and_My_Tasks_refuses_one()
    {
        await _cast.Mona.QuickAddAsync(_spring, "Poster");
        await using McpClient agent = await _cast.Workspace.Server.Agents.OpenMcpAsync((await _cast.Workspace.Server.Agents.ConnectAsync(_cast.Mona.Browser, AgentAccess.ReadOnly)).AccessToken);

        AgentPage<AgentTaskRow> listed = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { query = "find:projects kind:delivery" } });
        CallToolResult mine = await agent.CallToolAsync("list_my_tasks", McpClientCalls.Args(new { mine = new { query = "find:projects kind:delivery" } }), cancellationToken: Ct);

        Assert.Empty(listed.Items);
        Assert.Equal("Refused: InvalidFilter.", McpClientCalls.CodesOf(mine));
    }

    [Fact]
    public async Task A_team_or_person_the_searcher_may_not_read_keeps_its_name_back_and_narrows_to_nothing_beyond_what_they_may_read()
    {
        FilterGroup unknown = Projects(Is(FilterField.ProjectTeam, TestWorkspace.UNKNOWN_ID.ToString()), Owned(FilterOperator.Is, TestWorkspace.UNKNOWN_ID));
        SearchNames names = await _cast.Workspace.Server.Api<ISearchService>(_hadi.Browser).NameAsync(new SearchNameForm { Where = unknown }, Ct);

        Assert.Contains(names.Items, item => item is { Type: FilterValueType.Team, Name: null } && item.Id == TestWorkspace.UNKNOWN_ID);
        Assert.Contains(names.Items, item => item is { Type: FilterValueType.Person, Name: null } && item.Id == TestWorkspace.UNKNOWN_ID);
        Assert.Equal(Sorted(_spring, _chores, _engine), Ids(await SearchAsync(_hadi, Projects(Is(FilterField.ProjectTeam, TestWorkspace.UNKNOWN_ID.ToString())))));
        Assert.Empty(Ids(await SearchAsync(_hadi, Projects(Owned(FilterOperator.Is, _cast.Sami.Id)))));
        Assert.Equal([_secret], Ids(await SearchAsync(_cast.Mona, Projects(Owned(FilterOperator.Is, _cast.Sami.Id)))));
        Assert.Equal(Sorted(_spring, _chores), Ids(await SearchAsync(_hadi, Projects(Is(FilterField.ProjectTeam, _cast.ArtId.ToString())))));
    }

    private static FilterGroup Projects(params FilterCondition[] conditions) => new() { Of = FilterOf.Projects, Conditions = [.. conditions] };

    private static FilterCondition Is(FilterField field, string value) => new() { Field = field, Operator = FilterOperator.Is, Values = [value] };

    private static FilterCondition Named(FilterOperator filterOperator, string words) => new() { Field = FilterField.ProjectName, Operator = filterOperator, Values = [words] };

    private static FilterCondition Owned(FilterOperator filterOperator, long personId) => new() { Field = FilterField.ProjectOwner, Operator = filterOperator, Values = [personId.ToString()] };

    private static FilterCondition Flag(FilterField field, bool isNo) => new() { Field = field, Operator = FilterOperator.Is, IsNo = isNo };

    private static FilterCondition Dated(FilterField field, (FilterOperator Operator, FilterDate Date) asked) => new() { Field = field, Operator = asked.Operator, Date = asked.Date };

    private static List<long> Ids(SearchResults results) => results.Projects.Items.Select(project => project.Id).Order().ToList();

    private static List<long> Sorted(params long[] ids) => ids.Order().ToList();

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, FilterGroup? where) => FindAsync(member, new SearchForm { Where = where });

    private Task<SearchResults> FindAsync(TestWorkspace.Member member, SearchForm form) => _cast.Workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(form, Ct);

    private Task SetDatesAsync(long projectId, (DateOnly Start, DateOnly TargetFinish) dates) =>
        Projects(projectId == _engine ? _hadi : _cast.Mona).SetDatesAsync(new ProjectDatesForm { ProjectId = projectId, Start = new DateUpdate(dates.Start), TargetFinish = new DateUpdate(dates.TargetFinish) }, Ct);

    private Task<long> PostStatusAsync(TestWorkspace.Member by, (long ProjectId, StatusUpdateValue Value) update) =>
        _cast.Workspace.Server.Api<IStatusUpdateService>(by.Browser)
            .PostAsync(new NewStatusUpdateForm { ProjectId = update.ProjectId, Value = update.Value, Title = update.Value.ToString(), CurrentProgress = "Going.", NextSteps = "More." }, Ct);

    private IProjectService Projects(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IProjectService>(member.Browser);
}
