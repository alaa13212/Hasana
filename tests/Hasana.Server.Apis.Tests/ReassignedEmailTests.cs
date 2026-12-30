using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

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

    [Fact]
    public async Task When_another_person_takes_the_new_email_during_the_sign_in_it_keeps_the_old_one()
    {
        await WhileAddingAsync(new Person { Name = "Noor", Email = NEW, CreatedAt = HasanaServer.START }, async () => Assert.Equal(_sara, await SignInAsync(MOVED)));

        Assert.Equal(OLD, await EmailOfSaraAsync());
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
    public async Task Two_first_sign_ins_at_once_both_sign_the_one_new_person_in()
    {
        Person salem = new() { Name = STRANGER.Name!, Email = "salem@alnoor.example", ProviderSubject = STRANGER.Subject, CreatedAt = HasanaServer.START };
        long signedIn = 0;

        await WhileAddingAsync(salem, async () => signedIn = await SignInAsync(STRANGER with { Email = salem.Email }));

        Assert.Equal(salem.Id, signedIn);
    }

    [Fact]
    public async Task Two_accounts_with_one_email_at_once_link_the_person_to_the_first_alone()
    {
        Func<Task> SignInAs(string subject) => () => SignInAsync(new ProviderAccount(subject, _workspace.Admin.Email));

        (Refusal? first, Refusal? second) = await Server.InTurnAsync($"SELECT 1 FROM people WHERE id = {_workspace.Admin.Id} FOR UPDATE", (SignInAs("first"), SignInAs("second")));

        Assert.Equal((null, Refusal.EmailLinkedToAnotherProviderAccount), (first, second));
    }

    [Fact]
    public async Task A_reset_requested_for_the_old_email_while_it_changes_sends_nothing()
    {
        await AddPasswordAsync();
        int sentBefore = Outbox.Sent.Count;

        await Moving().GoFirstAsync(Server, () => RequestResetAsync(OLD));

        Assert.Equal(sentBefore, Outbox.Sent.Count);
        await using HasanaDbContext db = Server.OpenDatabase();
        Assert.False(await db.PasswordResets.AnyAsync(Ct));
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
    public async Task An_invite_waiting_for_the_admin_who_sends_it_does_not_yet_hold_the_invited_person()
    {
        Assert.True(_workspace.Admin.Id < _sara);
        RivalChange holdingBoth = new($"SELECT 1 FROM people WHERE id = {_workspace.Admin.Id} FOR UPDATE",
            db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {_sara} FOR UPDATE NOWAIT", Ct));

        await holdingBoth.GoFirstAsync(Server, () => Admin.InviteAsync(FormFor(_sara), Ct));

        Assert.Single(Outbox.SentTo(OLD));
    }

    [Fact]
    public async Task An_invite_confirmed_while_the_persons_email_changes_is_not_sent()
    {
        Refusal? outcome = null;

        await Moving().GoFirstAsync(Server, async () => outcome = await TestWorkspace.OutcomeAsync(() => Admin.InviteAsync(FormFor(_sara), Ct)));

        Assert.Equal(Refusal.InvitedPersonChanged, outcome);
        Assert.Empty(Outbox.Sent);
        await using HasanaDbContext db = Server.OpenDatabase();
        Assert.False(await db.People.AnyAsync(person => person.Email == OLD, Ct));
    }

    [Fact]
    public async Task An_invite_resent_while_the_persons_email_changes_is_unknown()
    {
        SentInvite sent = await Admin.InviteAsync(FormFor(_sara), Ct);
        RivalChange removing = new($"SELECT 1 FROM invites WHERE id = {sent.Id} FOR UPDATE", db => db.Invites.ExecuteDeleteAsync(Ct));
        Refusal? outcome = null;

        await removing.GoFirstAsync(Server, async () => outcome = await TestWorkspace.OutcomeAsync(() => Admin.ResendAsync(sent.Id, Ct)));

        Assert.Equal(Refusal.UnknownInvite, outcome);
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

    /// <summary>Sara's email changing to the new one in another request.</summary>
    private RivalChange Moving() => new($"SELECT 1 FROM people WHERE id = {_sara} FOR UPDATE",
        db => db.People.Where(person => person.Id == _sara).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.Email, NEW), Ct));

    /// <summary>Runs <paramref name="call" />, which must wait for it, while <paramref name="person" /> is added in another request.</summary>
    private async Task WhileAddingAsync(Person person, Func<Task> call)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        await using IDbContextTransaction adding = await db.Database.BeginTransactionAsync(Ct);
        db.People.Add(person);
        await db.SaveChangesAsync(Ct);
        Task calling = call();
        Task waiting = Server.WaitForBlockedAsync(1);
        Assert.True(await Task.WhenAny(calling, waiting) == waiting, "The call did not wait for the person being added.");
        await adding.CommitAsync(Ct);
        await calling;
    }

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
