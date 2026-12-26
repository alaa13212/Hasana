using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Invites that Noor, a workspace admin, sent before Noor was deactivated or lost the role.</summary>
public sealed class InvitesOfGoneAdminsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _omar = $"omar.{postgres.NextUniqueId()}@alnoor.example";
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _noor = null!;
    private SentInvite _sent = null!;

    private IInviteService Stranger => _workspace.Server.Api<IInviteService>(new CookieContainer());

    private IInviteService Admin => _workspace.Server.Api<IInviteService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _noor = await _workspace.AddAdminAsync("Noor Al-Saud");
        _sent = await _workspace.Server.Api<IInviteService>(_noor.Browser).InviteAsync(InviteTests.Form(form => form.Email = _omar), Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_link_of_a_deactivated_admin_no_longer_works_and_another_admin_sends_a_new_one()
    {
        Assert.False(Assert.Single(await Admin.ListAsync(Ct)).IsLinkStopped);
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_noor.Id, Ct);

        await AssertStoppedAsync();
        SentInvite resent = await Admin.ResendAsync(_sent.Id, Ct);

        Assert.Equal((_sent.Id, false), (Assert.Single(await Admin.ListAsync(Ct)).Id, Assert.Single(await Admin.ListAsync(Ct)).IsLinkStopped));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidInviteLink, () => Stranger.OpenAsync(_sent.Token, Ct));
        await Stranger.AcceptAsync(InviteTests.Accept(resent.Token), Ct);
    }

    [Fact]
    public async Task The_link_of_an_admin_who_lost_the_role_works_again_only_while_they_have_it_back()
    {
        await SetAdminAsync(false);
        await AssertStoppedAsync();

        await SetAdminAsync(true);

        Assert.False(Assert.Single(await Admin.ListAsync(Ct)).IsLinkStopped);
        await Stranger.AcceptAsync(InviteTests.Accept(_sent.Token), Ct);
    }

    [Fact]
    public async Task An_expired_link_of_a_gone_admin_says_no_more_than_that_it_does_not_work()
    {
        await SetAdminAsync(false);
        _workspace.Server.Clock.Advance(InviteLink.LIFETIME);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidInviteLink, () => Stranger.OpenAsync(_sent.Token, Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_acceptance_that_waits_while_the_sender_is_deactivated_or_loses_the_role_changes_nothing(bool isDeactivated)
    {
        RivalChange losing = new($"SELECT 1 FROM people WHERE id = {_noor.Id} FOR UPDATE", db => isDeactivated ? DeactivateAsync(db) : SetAdminAsync(db, false));
        CookieContainer browser = new();
        Refusal? outcome = null;

        await losing.GoFirstAsync(_workspace.Server,
            async () => outcome = await TestWorkspace.OutcomeAsync(() => _workspace.Server.Api<IInviteService>(browser).AcceptAsync(InviteTests.Accept(_sent.Token), Ct)));

        Assert.Equal(Refusal.InvalidInviteLink, outcome);
        Assert.Null((await _workspace.Server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Null(await db.People.Where(person => person.Email == _omar).Select(person => person.PasswordHash).SingleAsync(Ct));
        Assert.True(Assert.Single(await Admin.ListAsync(Ct)).IsLinkStopped);
    }

    /// <summary>Fails unless the link can be neither opened nor accepted and the invite is still listed, its link shown as stopped.</summary>
    private async Task AssertStoppedAsync()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidInviteLink, () => Stranger.OpenAsync(_sent.Token, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidInviteLink, () => Stranger.AcceptAsync(InviteTests.Accept(_sent.Token), Ct));
        WaitingInvite waiting = Assert.Single(await Admin.ListAsync(Ct));
        Assert.Equal((_sent.Id, true), (waiting.Id, waiting.IsLinkStopped));
    }

    private async Task SetAdminAsync(bool isAdmin)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await SetAdminAsync(db, isAdmin);
    }

    private Task SetAdminAsync(HasanaDbContext db, bool isAdmin) =>
        db.People.Where(person => person.Id == _noor.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.IsWorkspaceAdmin, isAdmin), Ct);

    private Task DeactivateAsync(HasanaDbContext db) =>
        db.People.Where(person => person.Id == _noor.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);
}
