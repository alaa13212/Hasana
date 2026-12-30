using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who is told of a task that lands in the Intake of Art, which has neither a lead nor a Dispatcher, below Studio, Product and Company.</summary>
public sealed class IntakeNobodyLeadsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _companyLead = null!;
    private TestWorkspace.Member _productLead = null!;
    private TestWorkspace.Member _productDispatcher = null!;
    private TestWorkspace.Member _studioDispatcher = null!;
    private TestWorkspace.Member _artist = null!;
    private TestWorkspace.Member _sender = null!;
    private long _product;
    private long _art;
    private long _sales;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long company = await _workspace.CreateTeamAsync("Company");
        _product = await _workspace.CreateTeamAsync("Product", company);
        long studio = await _workspace.CreateTeamAsync("Studio", _product);
        _art = await _workspace.CreateTeamAsync("Art", studio);
        _sales = await _workspace.CreateTeamAsync("Sales");
        _companyLead = await _workspace.AddPersonToAsync("Tariq Aziz", (company, TeamRole.Lead));
        _productLead = await _workspace.AddPersonToAsync("Nadia Mansour", (_product, TeamRole.Lead));
        _productDispatcher = await _workspace.AddPersonToAsync("Dana Omar", (_product, TeamRole.Dispatcher));
        _studioDispatcher = await _workspace.AddPersonToAsync("Dima Saleh", (studio, TeamRole.Dispatcher));
        _artist = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _sender = await _workspace.AddPersonToAsync("Mona Al-Saud", (_sales, TeamRole.Lead));
        _task = await _sender.QuickAddAsync(await _sender.CreateProjectAsync("Spring release", _sales), "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_leads_of_the_nearest_team_above_with_one_are_told_in_Team_intake()
    {
        TestWorkspace.Member secondLead = await _workspace.AddPersonToAsync("Huda Karim", (_product, TeamRole.Lead));

        await _sender.AssignTeamAsync(_task, _art);

        foreach (TestWorkspace.Member told in new[] { _productLead, secondLead })
        {
            InboxItemView item = Assert.Single(await _workspace.Server.Api<IInboxService>(told.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct));
            Assert.Equal((NoticeKind.LandedInIntake, _task, true), (item.Kind, item.TaskId, item.IsNew));
            Assert.Equal("⁨Mona Al-Saud⁩ sent ⁨Sketch the hero⁩ to ⁨Art⁩'s Intake", item.Text);
        }

        await AssertNotToldAsync(_companyLead, _productDispatcher, _studioDispatcher, _artist, _sender);
    }

    [Theory]
    [InlineData(TeamRole.Lead)]
    [InlineData(TeamRole.Dispatcher)]
    public async Task A_teams_own_lead_or_Dispatcher_is_told_instead_until_deactivated(TeamRole role)
    {
        TestWorkspace.Member own = await _workspace.AddPersonToAsync("Lina Haddad", (_art, role));

        await _sender.AssignTeamAsync(_task, _art);

        Assert.Equal((1, 0), (await ToldAsync(own), await ToldAsync(_productLead)));

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(own.Id, Ct);
        await _sender.AssignTeamAsync(await AddTaskAsync(), _art);

        Assert.Equal(1, await ToldAsync(_productLead));
    }

    [Fact]
    public async Task A_team_whose_only_lead_sent_the_task_tells_nobody_above()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _sender.Id, Role = TeamRole.Lead }, Ct);

        await _sender.AssignTeamAsync(_task, _art);

        await AssertNotToldAsync(_sender, _productLead, _companyLead);
    }

    [Fact]
    public async Task A_lead_above_who_sent_the_task_is_not_told_and_nobody_further_up_is()
    {
        long own = await _productLead.QuickAddAsync(await _productLead.CreateProjectAsync("Autumn release", _product), "Ink the hero");

        await _productLead.AssignTeamAsync(own, _art);

        await AssertNotToldAsync(_productLead, _companyLead);
    }

    [Fact]
    public async Task With_no_lead_anywhere_above_nobody_is_told_and_the_task_waits_in_the_Intake()
    {
        long lonely = await _workspace.CreateTeamAsync("Archive", await _workspace.CreateTeamAsync("Library"));

        await _sender.AssignTeamAsync(_task, lonely);

        await AssertNotToldAsync(_companyLead, _productLead, _sender);
        IReadOnlyList<IntakeGroup> intake = await _workspace.Server.Api<IIntakeService>(_sender.Browser).GetIntakeAsync(new IntakeQuery { TeamId = lonely }, Ct);
        Assert.Equal([_task], intake.SelectMany(group => group.Tasks).Select(row => row.Id));
    }

    [Fact]
    public async Task A_task_forwarded_there_and_one_returned_there_tell_the_lead_above_too()
    {
        await _sender.AssignTeamAsync(_task, _sales);
        await _sender.AssignTeamAsync(_task, _art);
        Assert.Equal(1, await ToldAsync(_productLead));

        await _productLead.AcceptAsync(_task, _artist.Id);
        await _artist.ReturnAsync(_task, "I am away next week");

        Assert.Equal((1, 1), (await ToldAsync(_productLead), await _workspace.ToldAsync(_productLead, NoticeKind.ReturnedToIntake)));
        Assert.Equal((0, 0), (await ToldAsync(_companyLead), await _workspace.ToldAsync(_companyLead, NoticeKind.ReturnedToIntake)));
    }

    private async Task<long> AddTaskAsync() => await _sender.QuickAddAsync(await _sender.CreateProjectAsync("Summer release", _sales), "Ink the hero");

    private Task<int> ToldAsync(TestWorkspace.Member member) => _workspace.ToldAsync(member, NoticeKind.LandedInIntake);

    private async Task AssertNotToldAsync(params TestWorkspace.Member[] members)
    {
        foreach (TestWorkspace.Member member in members)
            Assert.Equal((member.Id, 0), (member.Id, await ToldAsync(member)));
    }
}
