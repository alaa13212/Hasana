using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Pins;
using Hasana.Application.Refusals;
using Hasana.Application.Views;
using Hasana.Domain.Pins;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class PinScreenTests : LocalisedContextBase
{
    private const string LINKS = "#pins .nav-row-link";
    private const long PROJECT = DefaultServerAnswers.LAUNCH;
    private const long VIEW = 9;

    private static readonly SavedViewSummary LATE = new(VIEW, "Late work", false, new SavedViewSettings());
    private static readonly PinListing LAUNCH = PinListing.BeingPinned(new PinSubject(PinKind.Project, PROJECT), "Launch");
    private static readonly PinListing WEB = PinListing.BeingPinned(new PinSubject(PinKind.Team, 2), "Web");
    private static readonly PinListing CLIENTS = PinListing.BeingPinned(new PinSubject(PinKind.Portfolio, 3), "Clients");
    private static readonly PinListing LATE_WORK = PinListing.BeingPinned(LATE, new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = PROJECT }) with { PlaceName = "Launch" };

    private readonly StubChangeFeed _changes = new();
    private readonly StubBrowserDragging _dragging = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public PinScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Answer(LAUNCH, WEB, CLIENTS, LATE_WORK);
    }

    [Theory]
    [InlineData("en", "Pinned")]
    [InlineData("ar", "المثبتات")]
    public void The_menu_lists_every_kind_of_Pin_in_order_and_each_opens_its_page(string code, string heading)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(heading, shell.Find("#pins .menu-title").TextContent);
        Assert.Equal(["projects/1", "teams/2", "portfolios/3", $"projects/1?named={VIEW}"], shell.FindAll(LINKS).Select(link => link.GetAttribute("href")));
        Assert.Equal("Launch", shell.Find($"#pinned-savedview-{VIEW} .nav-row-within").TextContent);
        Assert.Contains(new LiveItem(LiveItemKind.Pins, DefaultServerAnswers.ADMIN.Id), _changes.Watching);
        AssertFitsAPhone(shell);
    }

    [Fact]
    public void Without_Pins_the_menu_shows_no_section_and_an_archived_project_stays_out_of_it()
    {
        UseLanguage("en");
        Answer(LAUNCH with { IsPutAway = true });

        Assert.Empty(Render<MainLayout>().FindAll("#pins"));
        Assert.True(Services.GetRequiredService<IPins>().IsPinned(LAUNCH.Subject));
    }

    [Theory]
    [InlineData("/projects/1", "projects/1")]
    [InlineData("/projects/1?named=9", "projects/1?named=9")]
    [InlineData("/projects/1?named=5", "projects/1")]
    [InlineData("/teams/2/workload", "teams/2")]
    [InlineData("/projects/11", "projects")]
    [InlineData("/teams", "teams")]
    [InlineData("/portfolios/4", "portfolios")]
    public void One_place_shows_as_current_the_Pin_before_the_list_it_comes_from(string address, string current)
    {
        UseLanguage("en");
        Navigation.NavigateTo(address);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal([current], shell.FindAll(".app-sidebar a[aria-current=page]").Select(link => link.GetAttribute("href")));
    }

    [Fact]
    public async Task Unpinning_shows_at_once_and_undoing_it_puts_the_Pin_back_where_it_stood()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        TaskCompletionSource<object?> unpinning = Server.Hold<IPinService>(service => service.UnpinAsync(default, default));

        shell.Find("#unpinned-team-2").Click();

        Assert.Equal(["Launch", "Clients", "Late work"], Names(shell));
        Answer(LAUNCH, CLIENTS, LATE_WORK);
        unpinning.SetResult(null);
        await shell.WaitForElement("#undo-button").ClickAsync();
        shell.WaitForAssertion(() => Assert.Single(Server.CallsTo<IPinService>(service => service.PinAsync(default!, default))));
        NewPinForm sent = Assert.Single(Server.Sent<IPinService, NewPinForm>(service => service.PinAsync(default!, default)));
        Assert.Equal((WEB.Subject, CLIENTS.Subject), (sent.Subject, sent.Before));
    }

    [Fact]
    public void A_refused_change_is_taken_back()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        TaskCompletionSource<object?> unpinning = Server.Hold<IPinService>(service => service.UnpinAsync(default, default));
        shell.Find("#unpinned-team-2").Click();

        unpinning.SetException(new RefusedException(Refusal.UnknownTeam));

        shell.WaitForAssertion(() => Assert.Equal(["Launch", "Web", "Clients", "Late work"], Names(shell)));
    }

    [Fact]
    public void Dragging_a_Pin_moves_it_to_the_place_of_another_at_once()
    {
        UseLanguage("en");
        Answer(LAUNCH with { IsPutAway = true }, WEB, CLIENTS, LATE_WORK);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Server.Hold<IPinService>(service => service.MovePinAsync(default!, default));

        _ = shell.InvokeAsync(() => _dragging.DropOnFirstAsync(new ItemDrop(SideNavRow.IdOf(WEB.Subject), null, 3)));

        shell.WaitForAssertion(() => Assert.Equal(["Clients", "Late work", "Web"], Names(shell)));
        MovePinForm sent = Assert.Single(Server.Sent<IPinService, MovePinForm>(service => service.MovePinAsync(default!, default)));
        Assert.Equal((WEB.Subject, LATE_WORK.Subject), (sent.Subject, sent.PlaceOf));
    }

    [Fact]
    public async Task The_menu_follows_live_updates_of_the_persons_Pins()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Answer(WEB);

        await shell.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Pins, DefaultServerAnswers.ADMIN.Id)));

        Assert.Equal(["Web"], Names(shell));
    }

    [Fact]
    public async Task The_view_a_page_shows_is_pinned_from_its_menu_also_by_someone_who_may_not_save_views()
    {
        UseLanguage("en");
        Answer();
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), new PageDefault(null, false));
        Server.Answer<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default), new FoundView(LATE));
        await Services.GetRequiredService<IPins>().LoadAsync();
        Navigation.NavigateTo($"/projects/{PROJECT}?{NamedViewAddress.QUERY}={VIEW}");
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(shown => shown.ProjectId, PROJECT));

        page.Find("#view-menu-toggle").Click();
        Assert.Equal("Pin to the menu", page.Find("#pin-view").TextContent.Trim());
        page.Find("#pin-view").Click();

        Assert.Equal(LATE_WORK.Subject, Assert.Single(Server.Sent<IPinService, NewPinForm>(service => service.PinAsync(default!, default))).Subject);
    }

    private static IEnumerable<string> Names(IRenderedComponent<MainLayout> shell) => shell.FindAll($"{LINKS} .truncate").Select(name => name.TextContent);

    private void Answer(params PinListing[] pins) => Server.Answer<IPinService, IReadOnlyList<PinListing>>(service => service.GetPinsAsync(default), pins);
}
