using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What happens to Sara's account when the organisation gives Sara a new email and the old one to somebody else.</summary>
public sealed class ReassignedEmailTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string OLD = "sara@alnoor.example";
    private const string NEW = "sara.alqahtani@alnoor.example";

    private static readonly ProviderAccount SARA = new("sara-at-provider", OLD, Name: "Sara Al-Qahtani");
    private static readonly ProviderAccount MOVED = SARA with { Email = "Sara.AlQahtani@alnoor.example" };
    private static readonly ProviderAccount STRANGER = new("salem-at-provider", OLD, Name: "Salem Nasser");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private long _sara;

    private HasanaSession Server => _workspace.Server;

    private Outbox Outbox => Server.Outbox;

    private IInviteService Admin => Server.Api<IInviteService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebWithEmail);
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        _sara = await SignInAsync(SARA);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_provider_sign_in_with_a_new_email_makes_it_the_one_the_person_signs_in_and_resets_with()
    {
        await AddPasswordAsync();

        Assert.Equal(_sara, await SignInAsync(MOVED));

        Assert.Equal(NEW, await EmailOfSaraAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.WrongEmailOrPassword, () => SignInWithPasswordAsync(OLD));
        await SignInWithPasswordAsync(NEW);
        int sentBefore = Outbox.Sent.Count;
        await RequestResetAsync(OLD);
        Assert.Equal(sentBefore, Outbox.Sent.Count);
        await RequestResetAsync(NEW);
        Assert.Single(Outbox.SentTo(NEW));
    }

    [Fact]
    public async Task A_password_reset_sent_to_the_old_email_stops_working()
    {
        await AddPasswordAsync();
        await RequestResetAsync(OLD);

        await SignInAsync(MOVED);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => Server.Api<IPasswordResetService>().ResetAsync(ResetForm(), Ct));
    }

    [Fact]
    public async Task An_invite_sent_to_the_old_email_stops_working()
    {
        SentInvite sent = await Admin.InviteAsync(FormFor(_sara), Ct);

        await SignInAsync(MOVED);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidInviteLink, () => Server.Api<IInviteService>().AcceptAsync(InviteTests.Accept(sent.Token), Ct));
        Assert.Empty(await Admin.ListAsync(Ct));
    }

    [Fact]
    public async Task A_sign_in_with_the_same_email_leaves_an_open_password_reset_working()
    {
        await AddPasswordAsync();
        await RequestResetAsync(OLD);

        await SignInAsync(SARA);

        await Server.Api<IPasswordResetService>().ResetAsync(ResetForm(), Ct);
    }

    [Fact]
    public async Task When_another_person_has_the_new_email_the_sign_in_keeps_the_old_one_and_the_log_says_why()
    {
        long holder = await SignInAsync(new ProviderAccount("noor-at-provider", NEW));
        await AddPasswordAsync();

        Assert.Equal(_sara, await SignInAsync(MOVED));

        Assert.Equal(OLD, await EmailOfSaraAsync());
        await SignInWithPasswordAsync(OLD);
        Assert.True(Server.Log.Has($"left the email of PersonId={_sara} as it was, HolderId={holder} already has"));
    }

    [Theory]
    [InlineData(NEW, false, Refusal.ProviderEmailNotVerified)]
    [InlineData("sara@outsider.example", true, Refusal.ProviderEmailNotAllowed)]
    public async Task A_refused_sign_in_leaves_the_email_as_it_was(string email, bool isVerified, Refusal expected)
    {
        await TestWorkspace.AssertRefusedAsync(expected, () => SignInAsync(SARA with { Email = email, IsEmailVerified = isVerified }));

        Assert.Equal(OLD, await EmailOfSaraAsync());
    }

    [Fact]
    public async Task The_sign_in_of_a_deactivated_person_leaves_their_email_as_it_was()
    {
        await DeactivateSaraAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => SignInAsync(MOVED));

        Assert.Equal(OLD, await EmailOfSaraAsync());
    }

    [Fact]
    public async Task After_a_change_of_provider_whoever_has_the_old_email_now_joins_as_a_new_person()
    {
        await SignInAsync(MOVED);
        await using (HasanaDbContext db = Server.OpenDatabase())
            await db.SignInProviders.ExecuteUpdateAsync(setters => setters.SetProperty(provider => provider.Issuer, "https://old.example"), Ct);
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);

        Assert.NotEqual(_sara, await SignInAsync(STRANGER));
        Assert.Equal(_sara, await SignInAsync(MOVED));
    }

    [Fact]
    public async Task An_invite_to_the_email_of_someone_who_signs_in_with_the_provider_names_them_and_is_not_sent()
    {
        UnconfirmedInviteException refused = await Assert.ThrowsAsync<UnconfirmedInviteException>(() => Admin.InviteAsync(FormFor(null), Ct));

        Assert.Equal(new PersonSummary(_sara, "Sara Al-Qahtani", OLD), refused.Holder);
        Assert.Empty(await Admin.ListAsync(Ct));
        Assert.Empty(Outbox.Sent);
    }

    [Fact]
    public async Task An_invite_confirmed_for_the_person_is_sent_to_them()
    {
        SentInvite sent = await Admin.InviteAsync(FormFor(_sara), Ct);

        Assert.Equal("Sara Al-Qahtani", (await Server.Api<IInviteService>().OpenAsync(sent.Token, Ct)).Name);
        Assert.Single(Outbox.SentTo(OLD));
    }

    [Fact]
    public async Task An_invite_confirmed_for_another_person_is_not_sent()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.InvitedPersonChanged, () => Admin.InviteAsync(FormFor(_workspace.Admin.Id), Ct));

        Assert.Empty(await Admin.ListAsync(Ct));
        Assert.Empty(Outbox.Sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deactivated_person_is_not_invited_nor_asked_about(bool isConfirmed)
    {
        await DeactivateSaraAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.InvitedPersonDeactivated, () => Admin.InviteAsync(FormFor(isConfirmed ? _sara : null), Ct));

        Assert.Empty(await Admin.ListAsync(Ct));
        Assert.Empty(Outbox.Sent);
    }

    [Fact]
    public async Task Deactivating_a_person_removes_their_waiting_invite()
    {
        SentInvite sent = await Admin.InviteAsync(FormFor(_sara), Ct);
        await DeactivateSaraAsync();

        Assert.Empty(await Admin.ListAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInvite, () => Admin.ResendAsync(sent.Id, Ct));

        Assert.Single(Outbox.Sent);
    }

    [Fact]
    public async Task The_first_sign_in_through_the_provider_removes_a_waiting_invite_and_a_later_invite_stays()
    {
        ProviderAccount noura = new("noura-at-provider", "noura@alnoor.example", Name: "Noura Al-Saud");
        await Admin.InviteAsync(new InviteForm { Name = "Noura", Email = noura.Email }, Ct);

        long id = await SignInAsync(noura);

        Assert.Empty(await Admin.ListAsync(Ct));
        SentInvite later = await Admin.InviteAsync(new InviteForm { Name = "Noura Typed", Email = noura.Email, ConfirmedPersonId = id }, Ct);
        await SignInAsync(noura);
        Assert.Equal((later.Id, "Noura"), (Assert.Single(await Admin.ListAsync(Ct)).Id, later.Name));
    }

    private static InviteForm FormFor(long? confirmedPersonId) => new() { Name = "Salem Nasser", Email = OLD, ConfirmedPersonId = confirmedPersonId };

    private Task DeactivateSaraAsync() => Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_sara, Ct);

    /// <summary>The id of the person <paramref name="account" /> signs in as.</summary>
    private async Task<long> SignInAsync(ProviderAccount account) => (await Server.SignInThroughProviderAsync(new CookieContainer(), account))!.Id;

    private Task SignInWithPasswordAsync(string email) =>
        Server.Api<ISignInService>(new CookieContainer()).SignInAsync(new PasswordSignIn { Email = email, Password = InviteTests.INVITED_PASSWORD }, Ct);

    /// <summary>Gives Sara a password account beside the one at the provider.</summary>
    private async Task AddPasswordAsync()
    {
        SentInvite sent = await Admin.InviteAsync(FormFor(_sara), Ct);
        await Server.Api<IInviteService>(new CookieContainer()).AcceptAsync(InviteTests.Accept(sent.Token), Ct);
    }

    private Task RequestResetAsync(string email) => Server.RequestPasswordResetAsync(email);

    /// <summary>A new password for the last link sent to the old email.</summary>
    private PasswordResetForm ResetForm() => new() { Token = Outbox.LastTokenTo(OLD), Password = InviteTests.INVITED_PASSWORD };

    private async Task<string> EmailOfSaraAsync() =>
        (await Server.Api<IPersonService>(_workspace.Admin.Browser).ListAsync(Ct)).Single(person => person.Id == _sara).Email;
}
