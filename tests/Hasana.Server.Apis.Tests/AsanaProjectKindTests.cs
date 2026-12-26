using Hasana.Application.Import;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>The kind of project each row of the mapping arrives as: how it is prefilled, who changes it and what that does to the sign-off.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaProjectKindTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string NO_RECORDS = """{"data":[]}""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    public async ValueTask InitializeAsync()
    {
        (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        _crawl.Asana.Changed["status_updates/1001"] = NO_RECORDS;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_project_with_a_date_a_milestone_or_a_status_update_is_prefilled_as_a_Delivery_project_and_any_other_as_a_Backlog()
    {
        _crawl.Offer(("1001", "Nothing planned", "Art"), ("1002", "Completed", "Art"), ("1010", "Starts", "Art"), ("1011", "Due", "Art"), ("1012", "Has a milestone", "Art"),
            ("1013", "Has a milestone among subtasks", "Art"), ("1014", "Has a status update", "Art"));
        _crawl.Describe("1002", """{"completed":true,"completed_at":"2025-03-01T10:00:00.000Z","start_on":null,"due_on":null}""");
        _crawl.Describe("1010", """{"start_on":"2026-11-01"}""");
        _crawl.Describe("1011", """{"due_on":"2027-01-31"}""");
        _crawl.Asana.Changed["projects/1012/tasks"] = """{"data":[{"gid":"2100","name":"Alpha","resource_subtype":"milestone","num_subtasks":0}]}""";
        _crawl.Asana.Changed["projects/1013/tasks"] = """{"data":[{"gid":"2101","name":"Parent","num_subtasks":1}]}""";
        _crawl.Asana.Changed["tasks/2101/subtasks"] = """{"data":[{"gid":"2102","name":"Beta","resource_subtype":"milestone","num_subtasks":0}]}""";
        _crawl.Asana.Changed["status_updates/1014"] = """{"data":[{"gid":"7100","title":"Week 1"}]}""";

        await _crawl.CrawlAsync();

        Assert.Equal(
            [
                ("Completed", ProjectKind.Backlog),
                ("Due", ProjectKind.Delivery),
                ("Has a milestone", ProjectKind.Delivery),
                ("Has a milestone among subtasks", ProjectKind.Delivery),
                ("Has a status update", ProjectKind.Delivery),
                ("Nothing planned", ProjectKind.Backlog),
                ("Starts", ProjectKind.Delivery),
            ],
            (await RowsAsync()).OrderBy(row => row.ProjectName, StringComparer.Ordinal).Select(row => (row.ProjectName, row.Kind)));
    }

    [Fact]
    public async Task A_later_crawl_never_changes_the_kind_of_a_row_whether_prefilled_or_chosen()
    {
        _crawl.Describe("1002", """{"due_on":"2027-01-31"}""");
        await _crawl.CrawlAsync();
        await ChooseAsync(_workspace.Admin, ("Old site", ProjectKind.Backlog));
        _crawl.Describe("1001", """{"due_on":"2027-01-31"}""");

        await _crawl.CrawlAgainAsync();

        Assert.Equal([ProjectKind.Backlog, ProjectKind.Backlog], (await RowsAsync()).Select(row => row.Kind));
    }

    [Fact]
    public async Task Changing_the_kind_clears_the_sign_off_unless_the_person_changing_it_signs_the_row()
    {
        await _crawl.CrawlAsync();
        await SignOffAsync("Spring release");

        AsanaMappingView byLead = await ChooseAsync(_lead, ("Spring release", ProjectKind.Delivery));
        ProjectMappingRow changedByLead = byLead.Projects.Single(row => row.ProjectName == "Spring release");
        Assert.Equal((ProjectKind.Delivery, MappingSignOff.SignedOff, _lead.Id), (changedByLead.Kind, changedByLead.SignOff, changedByLead.DecidedBy!.Id));

        ProjectMappingRow same = (await ChooseAsync(_workspace.Admin, ("Spring release", ProjectKind.Delivery))).Projects.Single(row => row.ProjectName == "Spring release");
        Assert.Equal(MappingSignOff.SignedOff, same.SignOff);

        ProjectMappingRow changedByAdmin = (await ChooseAsync(_workspace.Admin, ("Spring release", ProjectKind.Backlog))).Projects.Single(row => row.ProjectName == "Spring release");
        Assert.Equal((ProjectKind.Backlog, MappingSignOff.Awaiting, null, null), (changedByAdmin.Kind, changedByAdmin.SignOff, changedByAdmin.DecidedBy, changedByAdmin.DecidedAt));
    }

    [Fact]
    public async Task An_admin_changing_the_kind_tells_the_signers_that_the_row_awaits_them_again_and_ends_the_notice_that_it_was_sent_back()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        await SignOffAsync("Spring release");
        Assert.Equal(0, await _workspace.ToldAsync(_lead, NoticeKind.MappingAwaitsSignOff));

        await ChooseAsync(_workspace.Admin, ("Spring release", ProjectKind.Delivery));

        Assert.Equal(1, await _workspace.ToldAsync(_lead, NoticeKind.MappingAwaitsSignOff));
        Assert.Equal(0, await _workspace.ToldAsync(_workspace.Admin, NoticeKind.MappingAwaitsSignOff));

        await MappingOf(_lead).SendBackAsync(new ProjectSendBack { ProjectId = await ProjectIdAsync("Spring release"), Note = "This is a backlog" }, Ct);
        Assert.Equal((0, 1), (await _workspace.ToldAsync(_lead, NoticeKind.MappingAwaitsSignOff), await _workspace.ToldAsync(_workspace.Admin, NoticeKind.MappingSentBack)));

        await ChooseAsync(_workspace.Admin, ("Spring release", ProjectKind.Backlog));

        Assert.Equal((1, 0), (await _workspace.ToldAsync(_lead, NoticeKind.MappingAwaitsSignOff), await _workspace.ToldAsync(_workspace.Admin, NoticeKind.MappingSentBack)));
    }

    [Fact]
    public async Task An_admin_who_signs_a_row_no_lead_can_sign_keeps_its_sign_off_when_they_change_its_kind()
    {
        await _workspace.CreateTeamAsync("Leaderless");
        _crawl.Offer(("1001", "Spring release", "Leaderless"));
        await _crawl.CrawlAsync();
        await MappingOf(_workspace.Admin).SignOffAsync(new ProjectSignOff { ProjectId = await ProjectIdAsync("Spring release") }, Ct);

        ProjectMappingRow row = (await ChooseAsync(_workspace.Admin, ("Spring release", ProjectKind.Delivery))).Projects.Single();

        Assert.Equal((ProjectKind.Delivery, MappingSignOff.SignedOff), (row.Kind, row.SignOff));
    }

    [Fact]
    public async Task Only_a_workspace_admin_or_a_signer_of_the_row_changes_its_kind()
    {
        long games = await _workspace.CreateTeamAsync("Games");
        TestWorkspace.Member otherLead = await _workspace.AddPersonToAsync("Huda Salem", (games, TeamRole.Lead));
        TestWorkspace.Member stranger = await _workspace.AddPersonAsync("Sami Odeh");
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Pong", "Games"), ("1003", "Loose", null));
        await _crawl.CrawlAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.NotMappingSigner, () => ChooseAsync(otherLead, ("Spring release", ProjectKind.Delivery)));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotMappingSigner, () => ChooseAsync(_lead, ("Loose", ProjectKind.Delivery)));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotMappingSigner, () => ChooseAsync(stranger, ("Spring release", ProjectKind.Delivery)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectKind, () => ChooseAsync(_workspace.Admin, ("Spring release", (ProjectKind)99)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaProject,
            () => MappingOf(_workspace.Admin).ChangeKindAsync(new ProjectKindChoice { ProjectId = 999_999, Kind = ProjectKind.Delivery }, Ct));
        Assert.All(await RowsAsync(), row => Assert.Equal(ProjectKind.Backlog, row.Kind));

        AsanaMappingView loose = await ChooseAsync(_workspace.Admin, ("Loose", ProjectKind.Delivery));
        Assert.Equal(ProjectKind.Delivery, loose.Projects.Single(row => row.ProjectName == "Loose").Kind);
    }

    [Fact]
    public async Task A_change_of_kind_reaches_an_open_mapping()
    {
        await _crawl.CrawlAsync();
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(LiveItem.ImportMapping, signal.SignalAsync);

        await ChooseAsync(_workspace.Admin, ("Spring release", ProjectKind.Delivery));

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_kind_changed_as_the_lead_signs_the_row_loses_neither_change()
    {
        await _crawl.CrawlAsync();

        await Task.WhenAll(ChooseAsync(_workspace.Admin, ("Spring release", ProjectKind.Delivery)), SignOffAsync("Spring release"));

        ProjectMappingRow row = (await RowsAsync()).Single(mapping => mapping.ProjectName == "Spring release");
        Assert.Equal(ProjectKind.Delivery, row.Kind);
        Assert.Equal(row.SignOff == MappingSignOff.SignedOff ? _lead.Id : null, row.DecidedBy?.Id);
    }

    private IAsanaMappingService MappingOf(TestWorkspace.Member member) => _workspace.Server.Api<IAsanaMappingService>(member.Browser);

    private async Task<IReadOnlyList<ProjectMappingRow>> RowsAsync() => (await MappingOf(_workspace.Admin).GetAsync(new AsanaMappingQuery(), Ct)).Projects;

    private async Task<long> ProjectIdAsync(string name) => (await RowsAsync()).Single(row => row.ProjectName == name).ProjectId;

    private async Task SignOffAsync(string name) => await MappingOf(_lead).SignOffAsync(new ProjectSignOff { ProjectId = await ProjectIdAsync(name) }, Ct);

    private async Task<AsanaMappingView> ChooseAsync(TestWorkspace.Member member, (string Name, ProjectKind Kind) choice) =>
        await MappingOf(member).ChangeKindAsync(new ProjectKindChoice { ProjectId = await ProjectIdAsync(choice.Name), Kind = choice.Kind }, Ct);
}
