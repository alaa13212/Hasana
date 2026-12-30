using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Huda, a workspace admin, cancels the invite that was sent to Omar.</summary>
public sealed class InviteCancellingTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _email = $"omar.{postgres.NextUniqueId()}@alnoor.example";
    private TestWorkspace _workspace = null!;
    private SentInvite _sent = null!;
    private long _omar;
    private TestWorkspace.Member _lina = null!;

    private IInviteService Admin => _workspace.Server.Api<IInviteService>(_workspace.Admin.Browser);

    private IInviteService Stranger => _workspace.Server.Api<IInviteService>(new CookieContainer());

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _sent = await Admin.InviteAsync(InviteTests.Form(form => form.Email = _email), Ct);
        _omar = (await FindOmarAsync())!.Id;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_cancelled_invite_stops_at_once_and_goes_with_its_person_when_nothing_refers_to_them()
    {
        await Admin.CancelAsync(_sent.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidInviteLink, () => Stranger.OpenAsync(_sent.Token, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidInviteLink, () => Stranger.AcceptAsync(InviteTests.Accept(_sent.Token), Ct));
        Assert.Empty(await Admin.ListAsync(Ct));
        Assert.Null(await FindOmarAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInvite, () => Admin.CancelAsync(_sent.Id, Ct));
    }

    [Theory]
    [InlineData(Reference.Membership)]
    [InlineData(Reference.Task)]
    [InlineData(Reference.EarlierTask)]
    [InlineData(Reference.Mention)]
    public async Task Someone_referred_to_stays_as_not_joined_and_can_be_invited_again(Reference reference)
    {
        await ReferAsync(reference);

        await Admin.CancelAsync(_sent.Id, Ct);

        Assert.Empty(await Admin.ListAsync(Ct));
        Assert.Equal((_omar, true), await FindOmarAsync() is { } omar ? (omar.Id, omar.IsYetToJoin) : default);
        SentInvite again = await Admin.InviteAsync(InviteTests.Form(form => form.Email = _email), Ct);
        await Stranger.AcceptAsync(InviteTests.Accept(again.Token), Ct);
        Assert.False((await FindOmarAsync())!.IsYetToJoin);
    }

    [Fact]
    public async Task A_mention_of_somebody_whose_id_starts_with_theirs_does_not_keep_the_person()
    {
        long task = await AddTaskAsync();
        await _lina.DescribeAsync(task, $"Ask [@Somebody](hasana:person/{_omar}0)");

        await Admin.CancelAsync(_sent.Id, Ct);

        Assert.Null(await FindOmarAsync());
    }

    [Fact]
    public async Task Someone_who_joined_through_the_provider_stays_when_their_invite_is_cancelled()
    {
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.People.Where(person => person.Id == _omar).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.ProviderSubject, "omar-at-provider"), Ct);

        await Admin.CancelAsync(_sent.Id, Ct);

        Assert.Empty(await Admin.ListAsync(Ct));
        Assert.False((await FindOmarAsync())!.IsYetToJoin);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Of_an_acceptance_and_a_cancelling_at_the_same_moment_the_first_wins(bool isAcceptedFirst)
    {
        CookieContainer browser = new();
        Func<Task> accept = () => _workspace.Server.Api<IInviteService>(browser).AcceptAsync(InviteTests.Accept(_sent.Token), Ct);
        Func<Task> cancel = () => Admin.CancelAsync(_sent.Id, Ct);
        FormattableString held = $"SELECT 1 FROM people WHERE id = {_omar} FOR UPDATE";

        (Refusal?, Refusal?) outcomes = await _workspace.Server.InTurnAsync(held, isAcceptedFirst ? (accept, cancel) : (cancel, accept));

        Assert.Equal((null, isAcceptedFirst ? Refusal.UnknownInvite : Refusal.InvalidInviteLink), outcomes);
        Assert.Equal(isAcceptedFirst ? _omar : null, (await FindOmarAsync())?.Id);
        Assert.Equal(isAcceptedFirst ? _omar : null, (await _workspace.Server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person?.Id);
    }

    [Fact]
    public async Task A_cancelling_waits_for_a_change_that_is_about_to_refer_to_the_person()
    {
        long team = await _workspace.CreateTeamAsync("Studio");
        RivalChange joining = new($"SELECT 1 FROM people WHERE id = {_omar} FOR KEY SHARE", async db =>
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = team, PersonId = _omar, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        });

        await joining.GoFirstAsync(_workspace.Server, () => Admin.CancelAsync(_sent.Id, Ct));

        Assert.Equal("Studio", Assert.Single((await FindOmarAsync())!.Teams).Name);
    }

    [Fact]
    public async Task Only_a_workspace_admin_cancels_an_invite()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonAsync("Sara Al-Qahtani");

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => _workspace.Server.Api<IInviteService>(sara.Browser).CancelAsync(_sent.Id, Ct));

        Assert.Single(await Admin.ListAsync(Ct));
    }

    [Fact]
    public async Task An_opened_invite_says_whether_it_is_for_whoever_is_signed_in()
    {
        CookieContainer omar = _workspace.Server.CreateSessionBrowser(_omar, _workspace.Server.Clock.GetUtcNow());

        Assert.True((await _workspace.Server.Api<IInviteService>(omar).OpenAsync(_sent.Token, Ct)).IsForCaller);
        Assert.False((await Admin.OpenAsync(_sent.Token, Ct)).IsForCaller);
        Assert.False((await Stranger.OpenAsync(_sent.Token, Ct)).IsForCaller);
    }

    private async Task<ListedPerson?> FindOmarAsync() =>
        (await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).ListAsync(Ct)).SingleOrDefault(person => person.Email == _email);

    private async Task<long> AddTaskAsync()
    {
        long team = await _workspace.CreateTeamAsync("Studio");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (team, TeamRole.Lead));
        return await _lina.QuickAddAsync(await _lina.CreateProjectAsync("Atlas", team), "Draw the map");
    }

    /// <summary>Makes something refer to Omar.</summary>
    private async Task ReferAsync(Reference reference)
    {
        long task = await AddTaskAsync();
        if (reference == Reference.Mention)
        {
            await _lina.DescribeAsync(task, $"Ask [@Omar](hasana:person/{_omar})");
            return;
        }

        await using HasanaDbContext db = _workspace.OpenDatabase();
        if (reference == Reference.Membership)
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = await db.Teams.Select(team => team.Id).FirstAsync(Ct), PersonId = _omar, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }
        else if (reference == Reference.Task)
            await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.AssigneeId, _omar), Ct);
        else
            await db.TaskActivities.Where(entry => entry.TaskId == task).ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.AssigneeId, _omar), Ct);
    }

    /// <summary>What refers to a person.</summary>
    public enum Reference
    {
        Membership,
        Task,
        EarlierTask,
        Mention,
    }
}
