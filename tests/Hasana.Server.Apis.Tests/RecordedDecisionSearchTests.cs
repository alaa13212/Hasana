using Hasana.Application.Agents;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.Agents;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Recorded decisions as a kind of Search result, in the app and through an agent's search.</summary>
public sealed class RecordedDecisionSearchTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _admin = null!;
    private long _art;
    private long _public;
    private long _private;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        _admin = await _workspace.AddAdminAsync("Amal Admin");
        _public = await _mona.CreateProjectAsync("Spring release", _art);
        _private = await _mona.CreateProjectAsync("Secret plans", (_art, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_decision_is_found_by_what_and_why_with_its_project_and_the_words_in_what_first()
    {
        long inWhy = await RecordAsync("Pick a printer", form => form.Why = "The vendor quoted less for the gateway.");
        long inWhat = await RecordAsync("Use the vendor gateway");
        await RecordAsync("Ship in May");

        SearchResults found = await SearchAsync(_omar, "vendor GATEWAY");

        Assert.Equal([inWhat, inWhy], found.RecordedDecisions.Items.Select(result => result.Decision.Id));
        Assert.Equal(2, found.RecordedDecisions.Total);
        RecordedDecisionResult first = found.RecordedDecisions.Items[0];
        Assert.Equal((_public, "Spring release", "Use the vendor gateway", RecordedDecisionState.Standing), (first.Decision.ProjectId, first.ProjectName, first.Decision.What, first.Decision.State));
    }

    [Fact]
    public async Task Only_decisions_of_projects_the_searcher_may_read_are_found_and_counted()
    {
        long open = await RecordAsync("Hire a photographer");
        long secret = await RecordAsync("Hire a lawyer", form => form.ProjectId = _private);

        Assert.Equal([open], await DecisionIdsAsync(_omar, "hire"));
        Assert.Equal(1, (await SearchAsync(_omar, "hire")).RecordedDecisions.Total);
        Assert.Equal([secret, open], await DecisionIdsAsync(_mona, "hire"));
        Assert.Equal(2, (await SearchAsync(_admin, "hire")).RecordedDecisions.Total);
    }

    [Fact]
    public async Task A_withdrawn_decision_is_found_marked_withdrawn_after_standing_ones_of_equal_match()
    {
        long withdrawn = await RecordAsync("Move the launch");
        long older = await RecordAsync("Move the launch party", form => form.DecidedOn = Today().AddDays(-3));
        long inWhy = await RecordAsync("Rent a hall", form => form.Why = "So the launch can move indoors.");
        await Decisions(_mona).WithdrawAsync(withdrawn, Ct);

        SearchResults found = await SearchAsync(_omar, "launch");

        Assert.Equal([older, withdrawn, inWhy], found.RecordedDecisions.Items.Select(result => result.Decision.Id));
        Assert.Equal([RecordedDecisionState.Standing, RecordedDecisionState.Withdrawn, RecordedDecisionState.Standing], found.RecordedDecisions.Items.Select(result => result.Decision.State));
    }

    [Fact]
    public async Task A_superseded_decision_is_found_marked_superseded_after_standing_ones_and_before_withdrawn_ones_of_equal_match()
    {
        long superseded = await RecordAsync("Launch in May", form => form.DecidedOn = Today().AddDays(-5));
        long standing = await RecordAsync("Launch in June", form =>
        {
            form.DecidedOn = Today().AddDays(-10);
            form.SupersededDecisionIds = [superseded];
        });
        long withdrawn = await RecordAsync("Launch in April");
        await Decisions(_mona).WithdrawAsync(withdrawn, Ct);

        SearchResults found = await SearchAsync(_omar, "launch");

        Assert.Equal([(standing, RecordedDecisionState.Standing), (superseded, RecordedDecisionState.Superseded), (withdrawn, RecordedDecisionState.Withdrawn)],
            found.RecordedDecisions.Items.Select(result => (result.Decision.Id, result.Decision.State)));
        Assert.Equal(new SupersedingDecisionView(standing, "Launch in June") { ProjectId = _public }, found.RecordedDecisions.Items[1].Decision.SupersededBy);
    }

    [Fact]
    public async Task A_decision_stands_again_in_search_once_the_one_superseding_it_is_withdrawn()
    {
        long earlier = await RecordAsync("Print the posters");
        long newer = await RecordAsync("Print the posters in colour", form => form.SupersededDecisionIds = [earlier]);
        await Decisions(_mona).WithdrawAsync(newer, Ct);

        SearchResults found = await SearchAsync(_omar, "posters");

        Assert.Equal([(earlier, RecordedDecisionState.Standing), (newer, RecordedDecisionState.Withdrawn)], found.RecordedDecisions.Items.Select(result => (result.Decision.Id, result.Decision.State)));
        Assert.Null(found.RecordedDecisions.Items[0].Decision.SupersededBy);
    }

    [Fact]
    public async Task Decisions_are_left_out_of_a_deleted_project_and_out_of_a_search_by_filter_or_scope()
    {
        long kept = await RecordAsync("Order the banners");
        long gone = await _mona.CreateProjectAsync("Old fair", _art);
        await RecordAsync("Order the flyers", form => form.ProjectId = gone);
        await _workspace.Server.Api<IDeletionService>(_admin.Browser).DeleteProjectAsync(gone, Ct);

        Assert.Equal([kept], await DecisionIdsAsync(_omar, "order"));
        SearchResults scoped = await SearchAsync(_omar, new SearchForm { Text = "order", Scope = new SearchScope(SearchScopeKind.Project, _public) });
        SearchResults filtered = await SearchAsync(_omar, new SearchForm { Text = "order", Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [_public.ToString()] }] } });
        Assert.Equal((0, 0), (scoped.RecordedDecisions.Total, filtered.RecordedDecisions.Total));
    }

    [Fact]
    public async Task Naming_the_kind_shows_only_decisions_page_by_page()
    {
        for (int number = 1; number <= 7; number++)
            await RecordAsync($"Orion choice {number}", form => form.DecidedOn = Today().AddDays(-number));

        await _mona.QuickAddAsync(_public, "Orion task");

        SearchResults preview = await SearchAsync(_omar, "orion");
        SearchResults decisions = await SearchAsync(_omar, new SearchForm { Text = "orion", Kind = SearchKind.RecordedDecision, Offset = 2, Count = 3 });

        Assert.Equal((SearchForm.PREVIEW_COUNT, 7, 1), (preview.RecordedDecisions.Items.Count, preview.RecordedDecisions.Total, preview.Tasks.Total));
        Assert.Equal(["Orion choice 3", "Orion choice 4", "Orion choice 5"], decisions.RecordedDecisions.Items.Select(result => result.Decision.What));
        Assert.Equal((7, 0), (decisions.RecordedDecisions.Total, decisions.Tasks.Total));
    }

    [Fact]
    public async Task An_agents_search_returns_decisions_as_its_person_may_read_them_and_pages_through_them()
    {
        long open = await RecordAsync("Hire a photographer");
        long withdrawn = await RecordAsync("Hire a caterer");
        long superseded = await RecordAsync("Hire a florist", form => form.DecidedOn = Today().AddDays(-1));
        await RecordAsync("Hire a lawyer", form => form.ProjectId = _private);
        await Decisions(_mona).WithdrawAsync(withdrawn, Ct);
        await RecordAsync("Skip the flowers", form => form.SupersededDecisionIds = [superseded]);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_omar.Browser, AgentAccess.ReadOnly)).AccessToken);

        AgentSearchResults found = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = "hire" } });
        AgentSearchResults paged = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = "hire", kind = "RecordedDecision" } });

        Assert.Equal([(open, RecordedDecisionState.Standing), (superseded, RecordedDecisionState.Superseded), (withdrawn, RecordedDecisionState.Withdrawn)],
            found.RecordedDecisions.Items.Select(result => (result.Id, result.State)));
        Assert.Equal(("Spring release", "Hire a photographer"), (found.RecordedDecisions.Items[0].ProjectName, found.RecordedDecisions.Items[0].What));
        Assert.Equal(3, paged.RecordedDecisions.Items.Count);
        Assert.Null(paged.RecordedDecisions.NextCursor);
    }

    private IRecordedDecisionService Decisions(TestWorkspace.Member member) => _workspace.Server.Api<IRecordedDecisionService>(member.Browser);

    private Task<long> RecordAsync(string what, Action<RecordDecisionForm>? change = null)
    {
        RecordDecisionForm form = new() { ProjectId = _public, What = what, DecidedOn = Today() };
        change?.Invoke(form);
        return Decisions(_mona).RecordAsync(form, Ct);
    }

    private DateOnly Today() => DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, string text) => SearchAsync(member, new SearchForm { Text = text });

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, SearchForm form) => _workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(form, Ct);

    private async Task<List<long>> DecisionIdsAsync(TestWorkspace.Member member, string text) =>
        (await SearchAsync(member, new SearchForm { Text = text, Kind = SearchKind.RecordedDecision })).RecordedDecisions.Items.Select(result => result.Decision.Id).ToList();
}
