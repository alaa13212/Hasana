using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.SavedSearches;
using Hasana.Domain.Teams;
using Hasana.Server.Client.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

public sealed class SavedSearchTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_saved_search_keeps_its_words_filter_and_scope_and_lists_in_the_order_it_was_saved()
    {
        FilterGroup where = new() { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] }] };
        long first = await SaveAsync(_mona, New("  Mine  ", new SavedSearchContent { Text = "logo", Where = where, Scope = new SearchScope(SearchScopeKind.Project, 5) }));
        long second = await SaveAsync(_mona, New("Words", new SavedSearchContent { Text = "poster" }));

        SavedSearchSummary seen = (await Searches(_mona).GetSavedSearchAsync(first, Ct)).Search!;

        Assert.Equal(("Mine", "logo", true), (seen.Name, seen.Search.Text, seen.IsOwn));
        Assert.Equal(FilterAddress.Write(where), FilterAddress.Write(seen.Search.Where));
        Assert.Equal(new SearchScope(SearchScopeKind.Project, 5), seen.Search.Scope);
        Assert.Equal([first, second], (await Searches(_mona).GetSavedSearchesAsync(Ct)).Select(search => search.Id).ToArray());
    }

    [Fact]
    public async Task Saved_searches_are_listed_only_for_their_owner_and_names_need_not_be_unique()
    {
        await SaveAsync(_mona, New("Logo", new SavedSearchContent { Text = "logo" }));
        await SaveAsync(_mona, New("logo", new SavedSearchContent { Text = "logo" }));

        Assert.Equal(2, (await Searches(_mona).GetSavedSearchesAsync(Ct)).Count);
        Assert.Empty(await Searches(_sara).GetSavedSearchesAsync(Ct));
    }

    [Fact]
    public async Task Anyone_opens_a_saved_search_by_its_id_in_its_latest_version_and_only_its_owner_may_change_it()
    {
        long id = await SaveAsync(_mona, New("Logo", new SavedSearchContent { Text = "logo" }));
        await Searches(_mona).ChangeSavedSearchAsync(new ChangeSavedSearchForm { SavedSearchId = id, Content = new SavedSearchContent { Text = "poster" } }, Ct);

        SavedSearchSummary seen = (await Searches(_sara).GetSavedSearchAsync(id, Ct)).Search!;

        Assert.Equal(("poster", false), (seen.Search.Text, seen.IsOwn));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSavedSearch, () => Searches(_sara).ChangeSavedSearchAsync(new ChangeSavedSearchForm { SavedSearchId = id, Content = new SavedSearchContent { Text = "x" } }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSavedSearch, () => Searches(_sara).RenameSavedSearchAsync(new RenameSavedSearchForm { SavedSearchId = id, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSavedSearch, () => Searches(_sara).MoveSavedSearchAsync(new MoveSavedSearchForm { SavedSearchId = id, Places = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSavedSearch, () => Searches(_sara).DeleteSavedSearchAsync(id, Ct));
        Assert.Equal("poster", (await Searches(_mona).GetSavedSearchAsync(id, Ct)).Search!.Search.Text);
    }

    [Fact]
    public async Task Renaming_moving_and_deleting_keep_the_order_the_owner_dragged()
    {
        long a = await SaveAsync(_mona, New("A", new SavedSearchContent { Text = "a" }));
        long b = await SaveAsync(_mona, New("B", new SavedSearchContent { Text = "b" }));
        long c = await SaveAsync(_mona, New("C", new SavedSearchContent { Text = "c" }));

        await Searches(_mona).MoveSavedSearchAsync(new MoveSavedSearchForm { SavedSearchId = c, Places = -2 }, Ct);
        await Searches(_mona).MoveSavedSearchAsync(new MoveSavedSearchForm { SavedSearchId = a, Places = 9 }, Ct);
        await Searches(_mona).RenameSavedSearchAsync(new RenameSavedSearchForm { SavedSearchId = b, Name = " Bee " }, Ct);

        Assert.Equal([("C", c), ("Bee", b), ("A", a)], (await Searches(_mona).GetSavedSearchesAsync(Ct)).Select(search => (search.Name, search.Id)).ToArray());

        await Searches(_mona).DeleteSavedSearchAsync(b, Ct);

        Assert.Equal([c, a], (await Searches(_mona).GetSavedSearchesAsync(Ct)).Select(search => search.Id).ToArray());
        Assert.Null((await Searches(_sara).GetSavedSearchAsync(b, Ct)).Search);
    }

    [Fact]
    public async Task A_saved_search_needs_a_name_and_something_to_search_by()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidSavedSearchName, () => Searches(_mona).SaveSearchAsync(New(" ", new SavedSearchContent { Text = "logo" }), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidSavedSearchName, () => Searches(_mona).SaveSearchAsync(New(new string('n', 101), new SavedSearchContent { Text = "logo" }), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.EmptySavedSearch, () => Searches(_mona).SaveSearchAsync(New("Nothing", new SavedSearchContent { Text = "  " }), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SearchTooLong, () => Searches(_mona).SaveSearchAsync(New("Long", new SavedSearchContent { Text = new string('w', SearchForm.MAX_TEXT_LENGTH + 1) }), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => Searches(_mona).SaveSearchAsync(New("Bad", new SavedSearchContent { Where = new FilterGroup { Conditions = [null!] } }), Ct));
        Assert.Empty(await Searches(_mona).GetSavedSearchesAsync(Ct));
    }

    [Fact]
    public async Task A_filter_alone_or_a_scope_alone_makes_a_search()
    {
        FilterGroup where = new() { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] }] };

        await SaveAsync(_mona, New("Filter", new SavedSearchContent { Where = where }));
        await SaveAsync(_mona, New("Scope", new SavedSearchContent { Scope = new SearchScope(SearchScopeKind.Project, 5) }));

        Assert.Equal(2, (await Searches(_mona).GetSavedSearchesAsync(Ct)).Count);
    }

    [Fact]
    public async Task Live_updates_tell_only_the_owner_that_their_saved_searches_changed()
    {
        ChangeSignal signal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_mona.Browser);
        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.SavedSearches, _mona.Id), signal.SignalAsync);
        ChangeSignal other = new();
        await using IAsyncDisposable refused = await feed.WatchAsync(new LiveItem(LiveItemKind.SavedSearches, _sara.Id), other.SignalAsync);

        long id = await SaveAsync(_mona, New("Logo", new SavedSearchContent { Text = "logo" }));
        await signal.WaitAsync();
        await Searches(_mona).RenameSavedSearchAsync(new RenameSavedSearchForm { SavedSearchId = id, Name = "Poster" }, Ct);
        await signal.WaitAsync();
        await Searches(_mona).DeleteSavedSearchAsync(id, Ct);
        await signal.WaitAsync();

        await other.AssertNoneAsync();
    }

    private static NewSavedSearchForm New(string name, SavedSearchContent content) => new() { Name = name, Content = content };

    private Task<long> SaveAsync(TestWorkspace.Member member, NewSavedSearchForm form) => Searches(member).SaveSearchAsync(form, Ct);

    private ISavedSearchService Searches(TestWorkspace.Member member) => _workspace.Server.Api<ISavedSearchService>(member.Browser);
}
