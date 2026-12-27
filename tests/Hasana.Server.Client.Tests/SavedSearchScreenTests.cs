using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.SavedSearches;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SavedSearchScreenTests : LocalisedContextBase
{
    private const long LOGO = 7;
    private const long POSTER = 8;
    private const long OWN = 30;
    private const long OTHERS = 31;
    private const long MADE = 60;

    private static readonly FilterGroup LATE = ReadyFilters.Of(ReadyFilter.Late);

    private readonly StubChangeFeed _changes = new();
    private readonly StubBrowserDragging _dragging = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public SavedSearchScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        Server.Answer<ISavedSearchService, IReadOnlyList<SavedSearchListing>>(service => service.GetSavedSearchesAsync(default),
            [new SavedSearchListing(LOGO, "Logo work"), new SavedSearchListing(POSTER, "Posters")]);
        Server.Answer<ISavedSearchService, long, FoundSavedSearch>(service => service.GetSavedSearchAsync(default, default), id => new FoundSavedSearch(id switch
        {
            OWN => new SavedSearchSummary(OWN, "Late logos", new SearchQuery("logo", LATE), true),
            OTHERS => new SavedSearchSummary(OTHERS, "Their logos", new SearchQuery("logo", LATE), false),
            _ => null,
        }));
    }

    [Theory]
    [InlineData("en", "Saved searches")]
    [InlineData("ar", "عمليات البحث المحفوظة")]
    public void The_sidebar_lists_the_saved_searches_in_order_with_no_count_and_each_opens_by_its_id(string code, string heading)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(heading, shell.Find("#saved-searches .menu-title").TextContent);
        Assert.Equal(["Logo work", "Posters"], shell.FindAll("#saved-searches .saved-search-link").Select(link => link.TextContent.Trim()).ToArray());
        Assert.Equal($"search?saved={LOGO}", shell.Find($"#saved-search-{LOGO}").GetAttribute("href"));
        Assert.Contains(new LiveItem(LiveItemKind.SavedSearches, DefaultServerAnswers.ADMIN.Id), _changes.Watching);
        AssertFitsAPhone(shell);
    }

    [Fact]
    public void Without_saved_searches_the_sidebar_shows_no_section()
    {
        UseLanguage("en");
        Server.Answer<ISavedSearchService, IReadOnlyList<SavedSearchListing>>(service => service.GetSavedSearchesAsync(default), []);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Empty(shell.FindAll("#saved-searches"));
    }

    [Fact]
    public async Task The_sidebar_follows_live_updates_of_the_owners_saved_searches()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Server.Answer<ISavedSearchService, IReadOnlyList<SavedSearchListing>>(service => service.GetSavedSearchesAsync(default), [new SavedSearchListing(POSTER, "Posters")]);

        await shell.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.SavedSearches, DefaultServerAnswers.ADMIN.Id)));

        Assert.Equal(["Posters"], shell.FindAll("#saved-searches .saved-search-link").Select(link => link.TextContent.Trim()).ToArray());
    }

    [Fact]
    public void The_sidebar_marks_the_saved_search_the_page_shows()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"/search?q=logo&saved={POSTER}");

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal("page", shell.Find($"#saved-search-{POSTER}").GetAttribute("aria-current"));
        Assert.Null(shell.Find($"#saved-search-{LOGO}").GetAttribute("aria-current"));
    }

    [Fact]
    public void Renaming_from_the_sidebar_menu_sends_the_new_name()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.Find($"#saved-search-actions-{LOGO}-button").Click();
        Assert.Equal("Logo work", shell.Find($"#rename-saved-search-{LOGO}-name").GetAttribute("value"));
        shell.Find($"#rename-saved-search-{LOGO}-name").Change("Logos");
        shell.Find($"#rename-saved-search-{LOGO}-form").Submit();

        RenameSavedSearchForm sent = Assert.Single(Server.Sent<ISavedSearchService, RenameSavedSearchForm>(service => service.RenameSavedSearchAsync(default!, default)));
        Assert.Equal((LOGO, "Logos"), (sent.SavedSearchId, sent.Name));
    }

    [Fact]
    public void A_renamed_saved_search_shows_its_new_name_at_once_until_that_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> renaming = Server.Hold<ISavedSearchService>(service => service.RenameSavedSearchAsync(default!, default));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find($"#saved-search-actions-{LOGO}-button").Click();
        shell.Find($"#rename-saved-search-{LOGO}-name").Change("Logos");

        shell.Find($"#rename-saved-search-{LOGO}-form").Submit();

        Assert.Equal("Logos", shell.Find($"#saved-search-{LOGO}").TextContent.Trim());
        renaming.SetException(new RefusedException(Refusal.UnknownSavedSearch));
        shell.WaitForAssertion(() => Assert.Equal("Logo work", shell.Find($"#saved-search-{LOGO}").TextContent.Trim()));
    }

    [Fact]
    public void Removing_from_the_sidebar_menu_deletes_the_saved_search_after_asking()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.Find($"#saved-search-actions-{POSTER}-button").Click();
        Assert.Empty(Server.CallsTo<ISavedSearchService>(service => service.DeleteSavedSearchAsync(default, default)));
        shell.Find($"#delete-saved-search-{POSTER}-confirm").Click();

        Assert.Equal([POSTER], Server.Sent<ISavedSearchService, long>(service => service.DeleteSavedSearchAsync(default, default)).ToArray());
    }

    [Fact]
    public async Task Dragging_a_saved_search_to_another_place_moves_it_there()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        await shell.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(LOGO, null, 2)));

        MoveSavedSearchForm sent = Assert.Single(Server.Sent<ISavedSearchService, MoveSavedSearchForm>(service => service.MoveSavedSearchAsync(default!, default)));
        Assert.Equal((LOGO, 1), (sent.SavedSearchId, sent.Places));
    }

    [Theory]
    [InlineData("en", "Save search")]
    [InlineData("ar", "حفظ البحث")]
    public void Saving_a_search_prefills_its_name_with_the_words_typed_and_keeps_words_and_filter(string code, string title)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("logo", LATE)));

        Assert.Equal(title, page.Find("#save-search-open").TextContent.Trim());
        Assert.Equal("logo", page.Find("#save-search-name").GetAttribute("value"));
        page.Find("#save-search-form").Submit();

        NewSavedSearchForm sent = Assert.Single(Server.Sent<ISavedSearchService, NewSavedSearchForm>(service => service.SaveSearchAsync(default!, default)));
        Assert.Equal(("logo", FilterAddress.Write(LATE)), (sent.Content.Text, FilterAddress.Write(sent.Content.Where)));
        Assert.Contains($"saved={MADE}", Navigation.Uri);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Saved search")]
    [InlineData("ar", "بحث محفوظ")]
    public void A_search_by_filter_alone_is_prefilled_with_the_plain_name(string code, string name)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery(string.Empty, LATE)));

        Assert.Equal(name, page.Find("#save-search-name").GetAttribute("value"));
    }

    [Fact]
    public void A_search_with_nothing_to_search_by_offers_no_saving()
    {
        UseLanguage("en");

        IRenderedComponent<SearchPage> page = Show(SearchAddress.PATH);

        Assert.Empty(page.FindAll("#save-search-open"));
    }

    [Fact]
    public void A_saved_search_link_opens_the_same_search_in_its_latest_version()
    {
        UseLanguage("en");

        IRenderedComponent<SearchPage> page = Show(SearchAddress.WriteSaved(OWN));

        SearchForm sent = Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)).Last();
        Assert.Equal(("logo", FilterAddress.Write(LATE)), (sent.Text, FilterAddress.Write(sent.Where)));
        Assert.Contains($"saved={OWN}", Navigation.Uri);
        Assert.Empty(page.FindAll("#saved-search-gone"));
    }

    [Fact]
    public void Someone_who_does_not_own_the_saved_search_may_save_a_copy_but_not_change_it()
    {
        UseLanguage("en");

        IRenderedComponent<SearchPage> page = Show(SearchAddress.WriteSaved(OTHERS));

        Assert.Equal("Save a copy", page.Find("#save-search-open").TextContent.Trim());
        Assert.Equal("logo", page.Find("#save-search-name").GetAttribute("value"));
        Assert.Empty(page.FindAll("#save-search-changes"));
        page.Find("#save-search-form").Submit();
        Assert.Single(Server.CallsTo<ISavedSearchService>(service => service.SaveSearchAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Saved search")]
    [InlineData("ar", "بحث محفوظ")]
    public void A_copy_of_a_saved_search_without_words_is_prefilled_with_the_plain_name_not_the_name_it_copies(string code, string name)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery(string.Empty, LATE), OTHERS));

        Assert.Equal(name, page.Find("#save-search-name").GetAttribute("value"));
    }

    [Fact]
    public void The_owner_may_save_changed_words_and_filter_onto_the_saved_search()
    {
        UseLanguage("en");
        Show(SearchAddress.WriteSaved(OWN));
        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("poster"), OWN));

        Assert.Equal("Save changes", page.Find("#save-search-changes").TextContent.Trim());
        page.Find("#save-search-changes").Click();

        ChangeSavedSearchForm sent = Assert.Single(Server.Sent<ISavedSearchService, ChangeSavedSearchForm>(service => service.ChangeSavedSearchAsync(default!, default)));
        Assert.Equal((OWN, "poster", null), (sent.SavedSearchId, sent.Content.Text, FilterAddress.Write(sent.Content.Where)));
    }

    [Fact]
    public void Saved_changes_are_no_longer_offered_before_the_server_answers_and_are_again_when_it_refuses()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> saving = Server.Hold<ISavedSearchService>(service => service.ChangeSavedSearchAsync(default!, default));
        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("poster"), OWN));

        page.Find("#save-search-changes").Click();

        Assert.Empty(page.FindAll("#save-search-changes"));
        saving.SetException(new RefusedException(Refusal.UnknownSavedSearch));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#save-search-changes")));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void The_owner_is_offered_no_saving_of_changes_while_the_search_is_as_saved()
    {
        UseLanguage("en");

        IRenderedComponent<SearchPage> page = Show(SearchAddress.WriteSaved(OWN));

        Assert.Empty(page.FindAll("#save-search-changes"));
    }

    [Fact]
    public void A_deleted_saved_searchs_link_opens_the_search_with_a_notice()
    {
        UseLanguage("en");

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("logo"), 999));

        Assert.Equal("That saved search was deleted.", page.Find("#saved-search-gone").TextContent);
        Assert.Equal("Save search", page.Find("#save-search-open").TextContent.Trim());
    }

    private IRenderedComponent<SearchPage> Show(string path)
    {
        Navigation.NavigateTo(path);
        return Render<SearchPage>();
    }
}
