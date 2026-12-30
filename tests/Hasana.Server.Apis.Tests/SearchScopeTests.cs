using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Searching inside a project, team or Intake, and what the suggestions and names of a search's chips reveal.</summary>
public sealed class SearchScopeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _sub;
    private long _engineering;
    private long _spring;
    private long _autumn;
    private long _secret;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _sub = await _workspace.CreateTeamAsync("Concept art", _art);
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _spring = await _mona.CreateProjectAsync("Spring release", _art);
        _autumn = await _mona.CreateProjectAsync("Autumn release", _art);
        _secret = await _mona.CreateProjectAsync("Secret plans", (_art, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_guided_search_that_finds_nothing_in_its_place_shows_what_has_the_words_elsewhere()
    {
        long elsewhere = await _mona.QuickAddAsync(_autumn, "Harvest banner");
        await _mona.QuickAddAsync(_secret, "Harvest secret");
        SearchForm form = new() { Text = "harvest", Scope = new SearchScope(SearchScopeKind.Project, _spring), ShouldGuide = true };

        SearchResults near = await _workspace.Server.Api<ISearchService>(_omar.Browser).SearchAsync(form, Ct);

        Assert.Equal(NearMatch.Elsewhere, near.Near);
        Assert.Equal([elsewhere], near.Tasks.Items.Select(task => task.Id));
        form.ShouldGuide = false;
        Assert.True((await _workspace.Server.Api<ISearchService>(_omar.Browser).SearchAsync(form, Ct)).IsEmpty);
    }

    [Fact]
    public async Task A_project_scope_finds_the_tasks_with_a_Home_in_the_project_and_their_subtasks_and_nothing_else()
    {
        long inSpring = await _mona.QuickAddAsync(_spring, "Rig the cape");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = inSpring, Name = "Rig the sleeves" }, Ct);
        long inAutumn = await _mona.QuickAddAsync(_autumn, "Rig the boots");
        long listedBoth = await _mona.QuickAddAsync(_autumn, "Rig the hat");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = listedBoth, ProjectId = _spring }, Ct);

        SearchResults results = await SearchAsync(_mona, new SearchForm { Text = "rig", Scope = new SearchScope(SearchScopeKind.Project, _spring) });

        Assert.Equal(Sorted(inSpring, subtask, listedBoth), results.Tasks.Items.Select(task => task.Id).Order().ToList());
        Assert.DoesNotContain(inAutumn, results.Tasks.Items.Select(task => task.Id));
        Assert.Equal(3, results.Tasks.Total);
    }

    [Fact]
    public async Task A_scope_the_searcher_may_not_read_finds_nothing_as_one_that_does_not_exist()
    {
        await _mona.QuickAddAsync(_spring, "Rig the cape");
        await _mona.QuickAddAsync(_secret, "Rig the mask");

        foreach (long project in new[] { _secret, TestWorkspace.UNKNOWN_ID })
        {
            Assert.Equal(0, (await SearchAsync(_omar, new SearchForm { Text = "rig", Scope = new SearchScope(SearchScopeKind.Project, project) })).Tasks.Total);
            Assert.Equal(0, (await SearchAsync(_omar, new SearchForm { Scope = new SearchScope(SearchScopeKind.Project, project) })).Tasks.Total);
        }
    }

    [Fact]
    public async Task A_scope_makes_the_search_list_tasks_only_and_needs_no_words()
    {
        long task = await _mona.QuickAddAsync(_spring, "Spring release poster");

        SearchResults results = await SearchAsync(_mona, new SearchForm { Text = "release", Scope = new SearchScope(SearchScopeKind.Project, _spring) });
        SearchResults noWords = await SearchAsync(_mona, new SearchForm { Scope = new SearchScope(SearchScopeKind.Project, _spring) });

        Assert.Equal([task], results.Tasks.Items.Select(found => found.Id));
        Assert.Equal(0, results.Projects.Total + results.Teams.Total + results.People.Total);
        Assert.Equal([task], noWords.Tasks.Items.Select(found => found.Id));
    }

    [Fact]
    public async Task Operators_typed_in_the_words_filter_like_chips_and_a_value_naming_nobody_stays_words()
    {
        long mine = await _mona.QuickAddAsync(_spring, "Rig mine");
        long theirs = await _mona.QuickAddAsync(_spring, "Rig theirs");
        await _mona.AssignAsync(mine, _mona.Id);
        await _mona.AssignAsync(theirs, _lina.Id);

        SearchResults typed = await SearchAsync(_mona, new SearchForm { Text = "assignee:me is:open rig" });
        SearchResults operatorOnly = await SearchAsync(_mona, new SearchForm { Text = "assignee:me" });
        SearchResults unmatched = await SearchAsync(_mona, new SearchForm { Text = "assignee:nobody rig" });

        Assert.Equal([mine], typed.Tasks.Items.Select(task => task.Id));
        Assert.Equal([mine], operatorOnly.Tasks.Items.Select(task => task.Id));
        Assert.Equal(0, operatorOnly.Projects.Total + operatorOnly.Teams.Total + operatorOnly.People.Total);
        Assert.Empty(unmatched.Tasks.Items);
    }

    [Fact]
    public async Task A_scope_and_a_filter_both_have_to_hold()
    {
        long mine = await _mona.QuickAddAsync(_spring, "Mine");
        long theirs = await _mona.QuickAddAsync(_spring, "Theirs");
        long elsewhere = await _mona.QuickAddAsync(_autumn, "Elsewhere");
        await _mona.AssignAsync(mine, _mona.Id);
        await _mona.AssignAsync(elsewhere, _mona.Id);
        await _mona.AssignAsync(theirs, _lina.Id);
        FilterGroup assignedToMe = new() { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] }] };

        SearchResults results = await SearchAsync(_mona, new SearchForm { Where = assignedToMe, Scope = new SearchScope(SearchScopeKind.Project, _spring) });

        Assert.Equal([mine], results.Tasks.Items.Select(task => task.Id));
    }

    [Fact]
    public async Task A_filter_as_deep_as_a_filter_may_be_still_takes_a_scope()
    {
        long task = await _mona.QuickAddAsync(_spring, "Deep");
        FilterGroup deepest = new() { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["deep"] }] };
        FilterGroup filter = new() { Groups = [new FilterGroup { Groups = [deepest] }] };

        SearchResults results = await SearchAsync(_mona, new SearchForm { Where = filter, Scope = new SearchScope(SearchScopeKind.Project, _spring) });

        Assert.Equal([task], results.Tasks.Items.Select(found => found.Id));
    }

    [Fact]
    public async Task A_team_scope_finds_the_tasks_assigned_to_the_team_or_a_team_below_it()
    {
        long toArt = await _mona.QuickAddAsync(_spring, "For Art");
        long toSub = await _mona.QuickAddAsync(_spring, "For Concept art");
        long toEngineering = await _mona.QuickAddAsync(_spring, "For Engineering");
        long toPerson = await _mona.QuickAddAsync(_spring, "For a person of Art");
        await _lina.AssignTeamAsync(toArt, _art);
        await _lina.AssignTeamAsync(toSub, _sub);
        await _lina.AssignTeamAsync(toEngineering, _engineering);
        await _mona.AssignAsync(toPerson, _mona.Id);

        SearchResults top = await SearchAsync(_mona, new SearchForm { Scope = new SearchScope(SearchScopeKind.Team, _art) });
        SearchResults below = await SearchAsync(_mona, new SearchForm { Scope = new SearchScope(SearchScopeKind.Team, _sub) });

        Assert.Equal(Sorted(toArt, toSub, toPerson), top.Tasks.Items.Select(task => task.Id).Order().ToList());
        Assert.Equal([toSub], below.Tasks.Items.Select(task => task.Id));
    }

    [Fact]
    public async Task An_Intake_scope_finds_the_open_tasks_waiting_in_the_Intake_of_the_team_and_the_teams_below_it()
    {
        long waiting = await _mona.QuickAddAsync(_spring, "Waiting");
        long waitingBelow = await _mona.QuickAddAsync(_spring, "Waiting below");
        long taken = await _mona.QuickAddAsync(_spring, "Taken");
        long elsewhere = await _mona.QuickAddAsync(_spring, "In another Intake");
        await _lina.AssignTeamAsync(waiting, _art);
        await _lina.AssignTeamAsync(waitingBelow, _sub);
        await _lina.AssignTeamAsync(taken, _art);
        await _lina.AcceptAsync(taken, _mona.Id);
        await _lina.AssignTeamAsync(elsewhere, _engineering);

        SearchResults results = await SearchAsync(_mona, new SearchForm { Scope = new SearchScope(SearchScopeKind.Intake, _art) });

        Assert.Equal(Sorted(waiting, waitingBelow), results.Tasks.Items.Select(task => task.Id).Order().ToList());
    }

    [Fact]
    public async Task A_scope_the_searcher_may_not_read_or_that_does_not_exist_finds_nothing()
    {
        long secretTask = await _mona.QuickAddAsync(_secret, "Secret rig");
        await _mona.QuickAddAsync(_spring, "Public rig");

        SearchResults outsider = await SearchAsync(_omar, new SearchForm { Text = "rig", Scope = new SearchScope(SearchScopeKind.Project, _secret) });
        SearchResults insider = await SearchAsync(_mona, new SearchForm { Text = "rig", Scope = new SearchScope(SearchScopeKind.Project, _secret) });
        SearchResults gone = await SearchAsync(_mona, new SearchForm { Text = "rig", Scope = new SearchScope(SearchScopeKind.Team, 999_999) });
        SearchResults noIntake = await SearchAsync(_mona, new SearchForm { Text = "rig", Scope = new SearchScope(SearchScopeKind.Intake, 999_999) });

        Assert.Equal(0, outsider.Tasks.Total);
        Assert.Equal([secretTask], insider.Tasks.Items.Select(task => task.Id));
        Assert.Equal(0, gone.Tasks.Total + noIntake.Tasks.Total);
    }

    [Fact]
    public async Task Suggestions_are_the_people_teams_projects_sections_and_tags_the_searcher_may_read_with_the_typed_words()
    {
        long task = await _mona.QuickAddAsync(_spring, "Tagged");
        await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _spring, Name = "Review column" }, Ct);
        await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _secret, Name = "Review hidden" }, Ct);
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = task, Name = "Reviewed" }, Ct);

        IReadOnlyList<SearchSuggestion> people = await SuggestAsync(_omar, Typed(SearchOperator.Assignee, "had"));
        IReadOnlyList<SearchSuggestion> teams = await SuggestAsync(_omar, Typed(SearchOperator.Team, "art"));
        IReadOnlyList<SearchSuggestion> projects = await SuggestAsync(_omar, Typed(SearchOperator.Project, "release"));
        IReadOnlyList<SearchSuggestion> sections = await SuggestAsync(_mona, Typed(SearchOperator.Section, "review"));
        IReadOnlyList<SearchSuggestion> tags = await SuggestAsync(_mona, Typed(SearchOperator.Tag, "REVIEW"));

        Assert.Equal([_lina.Id], people.Select(person => person.Id));
        Assert.Equal(["Art", "Concept art"], teams.Select(team => team.Name).Order());
        Assert.Equal(["Autumn release", "Spring release"], projects.Select(project => project.Name));
        Assert.Equal(["Review column", "Review hidden"], sections.Select(section => section.Name));
        Assert.Equal(["Spring release", "Secret plans"], sections.Select(section => section.Detail));
        Assert.Equal(["Reviewed"], tags.Select(tag => tag.Name));
    }

    [Theory]
    [InlineData(SearchOperator.Assignee)]
    [InlineData(SearchOperator.Requester)]
    [InlineData(SearchOperator.Follower)]
    [InlineData(SearchOperator.Reviewer)]
    [InlineData(SearchOperator.Owner)]
    [InlineData(SearchOperator.Team)]
    [InlineData(SearchOperator.Project)]
    [InlineData(SearchOperator.Form)]
    public async Task An_operator_without_a_value_suggests_the_first_names_by_alphabet(SearchOperator searchOperator)
    {
        IReadOnlyList<string> names = (await SuggestAsync(_omar, Typed(searchOperator, string.Empty))).Select(found => found.Name).ToList();

        Assert.Equal(names.Order(StringComparer.InvariantCultureIgnoreCase), names);
        Assert.Equal(searchOperator == SearchOperator.Form, names.Count == 0);
        if (searchOperator == SearchOperator.Project)
            Assert.Equal(["Autumn release", "Spring release"], names);
    }

    [Fact]
    public async Task What_the_searcher_may_not_read_is_never_suggested_and_a_project_narrows_the_sections()
    {
        await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _secret, Name = "Hidden column" }, Ct);
        await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _spring, Name = "Shown column" }, Ct);
        await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _autumn, Name = "Other column" }, Ct);
        long task = await _mona.QuickAddAsync(_secret, "Secret task");
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = task, Name = "Hush" }, Ct);

        Assert.DoesNotContain("Secret plans", (await SuggestAsync(_omar, Typed(SearchOperator.Project, "secret"))).Select(project => project.Name));
        Assert.Equal(["Other column", "Shown column"], (await SuggestAsync(_omar, Typed(SearchOperator.Section, "column"))).Select(section => section.Name));
        Assert.Empty(await SuggestAsync(_omar, Typed(SearchOperator.Tag, "hush")));
        Assert.Equal(["Hidden column"], (await SuggestAsync(_mona, new SearchSuggestForm { Operator = SearchOperator.Section, Text = "column", ProjectId = _secret })).Select(section => section.Name));
    }

    [Fact]
    public async Task Suggestions_leave_out_a_deactivated_person_stop_at_a_few_and_need_no_lookup_for_other_operators()
    {
        for (int number = 0; number < SearchSuggestForm.MAX_COUNT + 2; number++)
            await _workspace.AddPersonToAsync($"Sam {number:00}", (_art, TeamRole.Member));

        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.People.Where(person => person.Id == _lina.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        Assert.Empty(await SuggestAsync(_omar, Typed(SearchOperator.Reviewer, "haddad")));
        Assert.Equal(SearchSuggestForm.MAX_COUNT, (await SuggestAsync(_omar, Typed(SearchOperator.Follower, "sam"))).Count);
        Assert.Empty(await SuggestAsync(_omar, Typed(SearchOperator.Is, "open")));
        Assert.Empty(await SuggestAsync(_omar, Typed(SearchOperator.Due, "today")));
        await TestWorkspace.AssertRefusedAsync(Refusal.SearchTooLong, () => SuggestAsync(_omar, Typed(SearchOperator.Assignee, new string('a', SearchForm.MAX_TEXT_LENGTH + 1))));
    }

    [Fact]
    public async Task Names_are_given_to_what_a_search_points_at_and_withheld_for_what_the_asker_may_not_read()
    {
        long section = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _secret, Name = "Hidden column" }, Ct);
        FilterGroup filter = new()
        {
            Conditions =
            [
                TypedConditions.Tasks.ConditionOf(SearchOperator.Assignee, _lina.Id),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Project, _secret),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Section, section),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Assignee, 999_999),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Assignee, FilterValues.ME)!,
            ],
        };
        SearchNameForm form = new() { Where = filter, Scope = new SearchScope(SearchScopeKind.Team, _sub) };

        SearchNames seen = await NameAsync(_mona, form);
        SearchNames hidden = await NameAsync(_omar, form);

        Assert.Equal("Lina Haddad", seen.NameOf(FilterValueType.Person, _lina.Id));
        Assert.Equal("Secret plans", seen.NameOf(FilterValueType.Project, _secret));
        Assert.Equal("Hidden column", seen.NameOf(FilterValueType.Section, section));
        Assert.Equal("Concept art", seen.NameOf(FilterValueType.Team, _sub));
        Assert.Null(seen.NameOf(FilterValueType.Person, 999_999));
        Assert.Equal("Lina Haddad", hidden.NameOf(FilterValueType.Person, _lina.Id));
        Assert.Contains(hidden.Items, item => item is { Type: FilterValueType.Project, Name: null } && item.Id == _secret);
        Assert.Null(hidden.NameOf(FilterValueType.Section, section));
    }

    [Fact]
    public async Task Several_filters_are_named_together_each_within_limits_of_its_own()
    {
        FilterGroup people = new() { Conditions = [.. Enumerable.Repeat(0, FilterRules.MAX_PARTS).Select(_ => TypedConditions.Tasks.ConditionOf(SearchOperator.Assignee, _lina.Id))] };
        FilterGroup deep = new() { Groups = [new FilterGroup { Groups = [new FilterGroup { Conditions = [TypedConditions.Tasks.ConditionOf(SearchOperator.Project, _secret)] }] }] };
        FilterGroup tooDeep = new() { Groups = [deep] };

        SearchNames names = await NameAsync(_mona, new SearchNameForm { MoreFilters = [people, deep] });

        Assert.Equal(("Lina Haddad", "Secret plans"), (names.NameOf(FilterValueType.Person, _lina.Id), names.NameOf(FilterValueType.Project, _secret)));
        Assert.Equal(2, names.Items.Count);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => NameAsync(_mona, new SearchNameForm { MoreFilters = [people, tooDeep] }));
    }

    [Fact]
    public async Task No_more_filters_are_named_together_than_a_rule_can_have_and_none_may_be_missing()
    {
        List<FilterGroup> most = Enumerable.Range(0, RuleBranches.MAX_IN_RULE + 1).Select(_ => new FilterGroup()).ToList();

        Assert.Empty((await NameAsync(_mona, new SearchNameForm { MoreFilters = most })).Items);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => NameAsync(_mona, new SearchNameForm { MoreFilters = [.. most, new FilterGroup()] }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => NameAsync(_mona, new SearchNameForm { MoreFilters = null! }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => NameAsync(_mona, new SearchNameForm { MoreFilters = [null!] }));
    }

    private static List<long> Sorted(params long[] ids) => ids.Order().ToList();

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, SearchForm form) => _workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(form, Ct);

    private static SearchSuggestForm Typed(SearchOperator searchOperator, string text) => new() { Operator = searchOperator, Text = text };

    private Task<IReadOnlyList<SearchSuggestion>> SuggestAsync(TestWorkspace.Member member, SearchSuggestForm form) => _workspace.Server.Api<ISearchService>(member.Browser).SuggestAsync(form, Ct);

    private Task<SearchNames> NameAsync(TestWorkspace.Member member, SearchNameForm form) => _workspace.Server.Api<ISearchService>(member.Browser).NameAsync(form, Ct);
}
