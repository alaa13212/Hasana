using Hasana.Application.LiveUpdates;
using Hasana.Application.Pins;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Views;
using Hasana.Domain.Pins;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class PinTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private PinSubject _team;
    private PinSubject _site;
    private PinSubject _portfolio;
    private PinSubject _view;
    private SavedViewTarget _sitePage = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (art, TeamRole.Member));
        long site = await _mona.CreateProjectAsync("Site", art);
        _sitePage = new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = site };
        _team = new PinSubject(PinKind.Team, art);
        _site = new PinSubject(PinKind.Project, site);
        _portfolio = new PinSubject(PinKind.Portfolio, await _workspace.Server.Api<IPortfolioService>(_mona.Browser).CreatePortfolioAsync(new NewPortfolioForm { Name = "Clients", TeamId = art }, Ct));
        _view = new PinSubject(PinKind.SavedView, await Views(_mona).CreateViewAsync(new NewViewForm { Target = _sitePage, Settings = new SavedViewSettings(), Name = "Late work" }, Ct));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Every_kind_of_Pin_is_listed_for_its_person_alone_in_the_order_pinned()
    {
        await PinAllAsync(_omar);
        await PinAllAsync(_omar);

        IReadOnlyList<PinListing> pins = await _omar.Pins.GetPinsAsync(Ct);

        Assert.Equal([(_site, "Site"), (_portfolio, "Clients"), (_team, "Art"), (_view, "Late work")], pins.Select(pin => (pin.Subject, pin.Name)));
        Assert.Equal((_sitePage, "Site"), (pins[^1].ViewOf, pins[^1].PlaceName));
        Assert.All(pins.SkipLast(1), pin => Assert.Null(pin.ViewOf));
        Assert.Empty(await _mona.Pins.GetPinsAsync(Ct));
    }

    [Fact]
    public async Task A_Pin_moves_to_the_place_of_another_and_goes_back_before_the_one_it_stood_before()
    {
        await PinAllAsync(_omar);

        await _omar.Pins.MovePinAsync(new MovePinForm { Subject = _view, PlaceOf = _portfolio }, Ct);
        Assert.Equal([_site, _view, _portfolio, _team], await SubjectsAsync(_omar));

        await _omar.Pins.MovePinAsync(new MovePinForm { Subject = _site, PlaceOf = _team }, Ct);
        Assert.Equal([_view, _portfolio, _team, _site], await SubjectsAsync(_omar));

        await _omar.Pins.UnpinAsync(_portfolio, Ct);
        await _omar.Pins.UnpinAsync(_portfolio, Ct);
        await _omar.Pins.MovePinAsync(new MovePinForm { Subject = _site, PlaceOf = _portfolio }, Ct);
        await _omar.Pins.PinAsync(new NewPinForm { Subject = _portfolio, Before = _team }, Ct);
        Assert.Equal([_view, _portfolio, _team, _site], await SubjectsAsync(_omar));
    }

    [Fact]
    public async Task What_a_person_may_no_longer_read_leaves_their_menu_and_an_archived_project_is_put_away()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonAsync("Huda Karim");
        await PinAllAsync(guest);

        await _mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = _site.Id, IsArchived = true }, Ct);
        Assert.Equal([_site], (await guest.Pins.GetPinsAsync(Ct)).Where(pin => pin.IsPutAway).Select(pin => pin.Subject));

        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _site.Id, Visibility = ItemVisibility.Private }, Ct);
        Assert.Equal([_portfolio, _team], await SubjectsAsync(guest));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => guest.Pins.PinAsync(NewPinForm.Of(_site), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => guest.Pins.PinAsync(NewPinForm.Of(_view), Ct));
    }

    [Fact]
    public async Task What_is_gone_or_has_no_link_is_refused_and_a_deleted_view_loses_its_Pin()
    {
        long mine = await Views(_omar).CreateViewAsync(new NewViewForm { Target = new SavedViewTarget { Page = SavedViewPage.MyTasks }, Settings = new SavedViewSettings(), Name = "Mine" }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => _omar.Pins.PinAsync(NewPinForm.Of(new PinSubject(PinKind.SavedView, mine)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => _omar.Pins.PinAsync(NewPinForm.Of(new PinSubject(PinKind.Team, 0)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => _omar.Pins.PinAsync(NewPinForm.Of(new PinSubject(PinKind.Portfolio, 0)), Ct));
        await PinAllAsync(_omar);

        await Views(_mona).DeleteViewAsync(new ViewReference { Target = _sitePage, ViewId = _view.Id }, Ct);

        Assert.Equal([_site, _portfolio, _team], await SubjectsAsync(_omar));
    }

    [Fact]
    public async Task A_changed_menu_reaches_the_persons_other_tabs()
    {
        ChangeSignal onPins = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Pins, _omar.Id), onPins.SignalAsync);

        await _omar.Pins.PinAsync(NewPinForm.Of(_team), Ct);

        await onPins.WaitAsync();
    }

    private async Task PinAllAsync(TestWorkspace.Member person)
    {
        foreach (PinSubject subject in new[] { _site, _portfolio, _team, _view })
            await person.Pins.PinAsync(NewPinForm.Of(subject), Ct);
    }

    private static async Task<IReadOnlyList<PinSubject>> SubjectsAsync(TestWorkspace.Member person) => (await person.Pins.GetPinsAsync(Ct)).Select(pin => pin.Subject).ToList();

    private ISavedViewService Views(TestWorkspace.Member person) => _workspace.Server.Api<ISavedViewService>(person.Browser);
}
