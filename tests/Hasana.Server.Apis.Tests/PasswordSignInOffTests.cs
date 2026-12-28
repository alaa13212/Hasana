using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;

namespace Hasana.Server.Apis.Tests;

/// <summary>Reset and invite links while a workspace admin has turned password sign-in off.</summary>
public sealed class PasswordSignInOffTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string MEMBER_EMAIL = "mona@alnoor.example";
    private const string NEW_PASSWORD = "a brand new passphrase";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CookieContainer _admin = new();
    private HasanaSession _server = null!;

    private Outbox Outbox => _server.Outbox;

    private IInviteService AdminInvites => _server.Api<IInviteService>(_admin);

    public async ValueTask InitializeAsync()
    {
        _server = HasanaServer.Start(postgres, ServerKind.WebWithEmail);
        await _server.Api<ISetupService>(_admin).SetUpAsync(SetupTests.Form(), Ct);
        await SignInProviderTests.ConnectAsync(_server, _admin);
        await _server.SignInThroughProviderAsync(_admin, new ProviderAccount("huda", SetupTests.ADMIN_EMAIL));
        SentInvite member = await AdminInvites.InviteAsync(new InviteForm { Name = "Mona Al-Saud", Email = MEMBER_EMAIL }, Ct);
        await _server.Api<IInviteService>().AcceptAsync(InviteTests.Accept(member.Token), Ct);
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task A_reset_link_neither_signs_in_nor_changes_the_password_until_password_sign_in_is_on_again()
    {
        await RequestResetAsync(MEMBER_EMAIL);
        PasswordResetForm form = new() { Token = Outbox.LastTokenTo(MEMBER_EMAIL), Password = NEW_PASSWORD };
        CookieContainer browser = new();
        await SwitchPasswordSignInAsync(false);

        await AssertRefusedAsync(() => _server.Api<IPasswordResetService>(browser).ResetAsync(form, Ct));

        Assert.Null(await SignedInAsync(browser));
        await SwitchPasswordSignInAsync(true);
        await _server.Api<ISignInService>().SignInAsync(new PasswordSignIn { Email = MEMBER_EMAIL, Password = InviteTests.INVITED_PASSWORD }, Ct);
        await _server.Api<IPasswordResetService>(browser).ResetAsync(form, Ct);
        Assert.Equal("Mona Al-Saud", (await SignedInAsync(browser))?.Name);
    }

    [Fact]
    public async Task Asking_for_a_reset_link_is_refused_alike_for_every_email_and_none_is_sent()
    {
        int sentBefore = Outbox.Sent.Count;
        await SwitchPasswordSignInAsync(false);

        await AssertRefusedAsync(() => RequestResetAsync(MEMBER_EMAIL));
        await AssertRefusedAsync(() => RequestResetAsync("nobody@alnoor.example"));

        Assert.Equal(sentBefore, Outbox.Sent.Count);
    }

    [Fact]
    public async Task A_request_still_queued_when_password_sign_in_is_turned_off_sends_nothing()
    {
        int sentBefore = Outbox.Sent.Count;
        await _server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = MEMBER_EMAIL }, Ct);
        await SwitchPasswordSignInAsync(false);

        await _server.SendPasswordResetsAsync();

        Assert.Equal(sentBefore, Outbox.Sent.Count);
    }

    [Fact]
    public async Task A_waiting_invite_is_not_accepted_until_password_sign_in_is_on_again()
    {
        SentInvite sent = await AdminInvites.InviteAsync(InviteTests.Form(), Ct);
        CookieContainer browser = new();
        await SwitchPasswordSignInAsync(false);

        await AssertRefusedAsync(() => _server.Api<IInviteService>(browser).AcceptAsync(InviteTests.Accept(sent.Token), Ct));

        Assert.Null(await SignedInAsync(browser));
        await SwitchPasswordSignInAsync(true);
        _server.Clock.Advance(InviteLink.LIFETIME - TimeSpan.FromMinutes(1));
        await _server.Api<IInviteService>(browser).AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        Assert.Equal("Omar Haddad", (await SignedInAsync(browser))?.Name);
    }

    [Fact]
    public async Task No_invite_is_sent_or_resent_and_the_waiting_link_stays_as_it_was()
    {
        SentInvite sent = await AdminInvites.InviteAsync(InviteTests.Form(), Ct);
        int sentBefore = Outbox.Sent.Count;
        await SwitchPasswordSignInAsync(false);

        await AssertRefusedAsync(() => AdminInvites.InviteAsync(new InviteForm { Name = "Sara Nasser", Email = "sara@alnoor.example" }, Ct));
        await AssertRefusedAsync(() => AdminInvites.ResendAsync(sent.Id, Ct));

        Assert.Equal(sentBefore, Outbox.Sent.Count);
        Assert.Equal(sent.Id, Assert.Single(await AdminInvites.ListAsync(Ct)).Id);
        Assert.Equal("Omar Haddad", (await _server.Api<IInviteService>().OpenAsync(sent.Token, Ct)).Name);
    }

    private static async Task AssertRefusedAsync(Func<Task> call) =>
        Assert.Equal(Refusal.PasswordSignInOff, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    private Task RequestResetAsync(string email) => _server.RequestPasswordResetAsync(email);

    private Task SwitchPasswordSignInAsync(bool isOn) =>
        _server.Api<ISignInProviderService>(_admin).SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = isOn }, Ct);

    private async Task<SignedInPerson?> SignedInAsync(CookieContainer browser) =>
        (await _server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person;
}
