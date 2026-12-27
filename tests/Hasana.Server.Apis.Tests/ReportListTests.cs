using Hasana.Application.Pins;
using Hasana.Application.Deletion;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Search;
using Hasana.Application.Teams;
using Hasana.Domain.Reports;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which Reports the Reports page lists and its box finds: Art with Characters below it and Mona and Lina in Art, and Engineering with Omar.</summary>
public sealed class ReportListTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtReviewersCast _cast = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _guest = null!;
    private long _characters;
    private long _engineering;
    private long _secret;

    public async ValueTask InitializeAsync()
    {
        (_cast, _omar, _engineering) = await EngineeringCast.StartAsync(postgres);
        _characters = await _cast.Workspace.CreateTeamAsync("Characters", _cast.ArtId);
        _guest = await _cast.Workspace.AddPersonToAsync("Guest Gamal", (_cast.ArtId, TeamRole.Guest));
        _secret = await _omar.CreateProjectAsync("Secret engine", (_engineering, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task It_lists_the_reader_s_teams_and_those_below_ones_they_lead_their_pinned_projects_and_their_teams_portfolios()
    {
        long launches = await PortfolioAsync(_cast.Lina, ("Launches", _cast.ArtId, ItemVisibility.Public));
        await PortfolioAsync(_omar, ("Engines", _engineering, ItemVisibility.Public));
        await _cast.Mona.Pins.PinAsync(NewPinForm.OfProject(_cast.ProjectId), Ct);

        ReportList mona = await ListAsync(_cast.Mona);
        ReportList lina = await ListAsync(_cast.Lina);
        ReportList guest = await ListAsync(_guest);

        Assert.Equal([new ReportLink(Team(_cast.ArtId), "Art", null)], mona.Teams);
        Assert.Equal([new ReportLink(Team(_cast.ArtId), "Art", null), new ReportLink(Team(_characters), "Characters", "Art")], lina.Teams);
        Assert.Equal([new ReportLink(Project(_cast.ProjectId), "Spring release", "Art")], mona.PinnedProjects);
        Assert.Equal([new ReportLink(Portfolio(launches), "Launches", "Art")], mona.Portfolios);
        Assert.Empty(lina.PinnedProjects);
        Assert.Equal((0, 0, 0), (guest.Teams.Count, guest.PinnedProjects.Count, guest.Opened.Count));
    }

    [Fact]
    public async Task A_guest_s_list_has_the_portfolios_they_may_read_of_the_teams_they_are_a_guest_of()
    {
        long launches = await PortfolioAsync(_cast.Lina, ("Launches", _cast.ArtId, ItemVisibility.Public));
        await PortfolioAsync(_cast.Lina, ("Hidden", _cast.ArtId, ItemVisibility.Private));
        await PortfolioAsync(_cast.Lina, ("Faces", _characters, ItemVisibility.Public));
        await PortfolioAsync(_omar, ("Engines", _engineering, ItemVisibility.Public));

        ReportList guest = await ListAsync(_guest);

        Assert.Equal([new ReportLink(Portfolio(launches), "Launches", "Art")], guest.Portfolios);
        Assert.Empty(guest.Teams);
        await OpenAsync(_guest, Portfolio(launches));
        Assert.Equal([Portfolio(launches)], (await ListAsync(_guest)).Opened.Select(report => report.Subject));
    }

    [Fact]
    public async Task Of_more_items_with_one_name_than_the_box_answers_the_first_made_are_found()
    {
        List<long> projects = new();
        for (int count = 0; count <= FindReportForm.MAX_COUNT; count++)
            projects.Add(await _cast.Mona.CreateProjectAsync("Trailer", _cast.ArtId));

        IReadOnlyList<ReportLink> found = await Lists(_cast.Mona).FindAsync(new FindReportForm { Text = "trailer" }, Ct);

        Assert.Equal(projects.Take(FindReportForm.MAX_COUNT).Select(Project), found.Select(report => report.Subject));
    }

    [Fact]
    public async Task Reports_opened_lately_are_remembered_for_each_person_latest_first()
    {
        long launches = await PortfolioAsync(_cast.Lina, ("Launches", _cast.ArtId, ItemVisibility.Public));
        await OpenAsync(_cast.Mona, Team(_cast.ArtId), Project(_cast.ProjectId), Portfolio(launches), Team(_cast.ArtId));
        await Reports(_cast.Mona).GetMineAsync(new ReportQuery(), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReportNotAllowed, () => OpenAsync(_cast.Mona, Team(_engineering)));

        Assert.Equal([new ReportLink(Team(_cast.ArtId), "Art", null), new ReportLink(Portfolio(launches), "Launches", "Art"), new ReportLink(Project(_cast.ProjectId), "Spring release", "Art")],
            (await ListAsync(_cast.Mona)).Opened);
        Assert.Empty((await ListAsync(_cast.Lina)).Opened);
    }

    [Fact]
    public async Task A_Report_opened_in_several_tabs_at_once_is_listed_once()
    {
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Reports(_cast.Mona).GetTeamAsync(_cast.ArtId, new ReportQuery(), Ct)));

        Assert.Equal([Team(_cast.ArtId)], (await ListAsync(_cast.Mona)).Opened.Select(report => report.Subject));
    }

    [Fact]
    public async Task Only_the_latest_ten_opened_are_listed()
    {
        List<long> projects = new();
        for (int count = 0; count <= ReportList.MAX_OPENED; count++)
            projects.Add(await _cast.Mona.CreateProjectAsync($"Project {count}", _cast.ArtId));

        await OpenAsync(_cast.Mona, projects.Select(Project).ToArray());

        Assert.Equal(Enumerable.Reverse(projects).Take(ReportList.MAX_OPENED).Select(Project), (await ListAsync(_cast.Mona)).Opened.Select(report => report.Subject));
    }

    [Fact]
    public async Task A_Report_whose_access_ended_leaves_the_lists_and_the_box()
    {
        long board = await PortfolioAsync(_omar, ("Secret board", _engineering, ItemVisibility.Private));
        long gone = await _cast.Mona.CreateProjectAsync("Secret garden", _cast.ArtId);
        await _omar.Teams.SetMemberAsync(new MembershipForm { TeamId = _engineering, PersonId = _cast.Mona.Id, Role = TeamRole.Member }, Ct);
        await _cast.Mona.Pins.PinAsync(NewPinForm.OfProject(_secret), Ct);
        await OpenAsync(_cast.Mona, Team(_engineering), Project(_secret), Portfolio(board), Project(gone));
        Assert.Equal((4, 1, 1), await CountsAsync());
        Assert.Equal(["Secret board", "Secret engine", "Secret garden"], await FindAsync(_cast.Mona, "secret"));

        await _omar.Teams.RemoveMemberAsync(_engineering, _cast.Mona.Id, Ct);
        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser).DeleteProjectAsync(gone, Ct);

        Assert.Equal((0, 0, 0), await CountsAsync());
        Assert.Empty(await FindAsync(_cast.Mona, "secret"));

        async Task<(int Opened, int Pinned, int Portfolios)> CountsAsync()
        {
            ReportList list = await ListAsync(_cast.Mona);
            return (list.Opened.Count, list.PinnedProjects.Count, list.Portfolios.Count);
        }
    }

    [Fact]
    public async Task The_box_finds_any_team_project_or_portfolio_whose_Report_the_reader_may_open()
    {
        await PortfolioAsync(_omar, ("Engine launches", _engineering, ItemVisibility.Public));
        await _omar.CreateProjectAsync("New engine", _engineering);

        Assert.Equal(["Engine launches", "New engine"], await FindAsync(_cast.Mona, "engin"));
        Assert.Equal(["Engine launches", "Engineering", "New engine", "Secret engine"], await FindAsync(_omar, "engin"));
        Assert.Equal(["Characters"], await FindAsync(_cast.Mona, "charact"));
        Assert.Empty(await FindAsync(_guest, "charact"));
        Assert.Contains("Art", await FindAsync(_cast.Mona, " "));
        await TestWorkspace.AssertRefusedAsync(Refusal.SearchTooLong, () => FindAsync(_cast.Mona, new string('a', SearchForm.MAX_TEXT_LENGTH + 1)));
    }

    private static ReportSubject Team(long id) => new(ReportSubjectKind.Team, id);

    private static ReportSubject Project(long id) => new(ReportSubjectKind.Project, id);

    private static ReportSubject Portfolio(long id) => new(ReportSubjectKind.Portfolio, id);

    private IReportService Reports(TestWorkspace.Member reader) => _cast.Workspace.Server.Api<IReportService>(reader.Browser);

    private IReportListService Lists(TestWorkspace.Member reader) => _cast.Workspace.Server.Api<IReportListService>(reader.Browser);

    private Task<ReportList> ListAsync(TestWorkspace.Member reader) => Lists(reader).GetAsync(Ct);

    private async Task<IEnumerable<string>> FindAsync(TestWorkspace.Member reader, string text) => (await Lists(reader).FindAsync(new FindReportForm { Text = text }, Ct)).Select(report => report.Name);

    private Task<long> PortfolioAsync(TestWorkspace.Member by, (string Name, long TeamId, ItemVisibility Visibility) portfolio) => _cast.Workspace.Server.Api<IPortfolioService>(by.Browser)
        .CreatePortfolioAsync(new NewPortfolioForm { Name = portfolio.Name, TeamId = portfolio.TeamId, Visibility = portfolio.Visibility }, Ct);

    /// <summary>Opens the Reports of <paramref name="subjects" /> as <paramref name="reader" />, a minute apart.</summary>
    private async Task OpenAsync(TestWorkspace.Member reader, params ReportSubject[] subjects)
    {
        foreach (ReportSubject subject in subjects)
        {
            _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
            await (subject.Kind switch
            {
                ReportSubjectKind.Team => Reports(reader).GetTeamAsync(subject.Id, new ReportQuery(), Ct),
                ReportSubjectKind.Project => Reports(reader).GetProjectAsync(subject.Id, new ReportQuery(), Ct),
                _ => Reports(reader).GetPortfolioAsync(subject.Id, new ReportQuery(), Ct),
            });
        }
    }
}
