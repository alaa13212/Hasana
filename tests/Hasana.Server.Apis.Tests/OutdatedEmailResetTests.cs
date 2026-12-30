using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Password resets of Sara, whose sign-in provider gives another email than the one Hasana keeps because somebody else has it.</summary>
public sealed class OutdatedEmailResetTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string KEPT = "sara@alnoor.example";
    private const string TAKEN = "sara.alqahtani@alnoor.example";
    private const string NEW_PASSWORD = "a brand new passphrase";

    private static readonly ProviderAccount SARA = new("sara-at-provider", KEPT, Name: "Sara Al-Qahtani");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private long _sara;
    private int _sentBefore;

    private HasanaSession Server => _workspace.Server;

    private Outbox Outbox => Server.Outbox;

    /// <summary>How many reset links were emailed.</summary>
    private int SentCount => Outbox.Sent.Count - _sentBefore;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebWithEmail);
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        await SignInAsync(new ProviderAccount("noor-at-provider", TAKEN));
        _sara = await SignInAsync(SARA);
        SentInvite sent = await Server.Api<IInviteService>(_workspace.Admin.Browser)
            .InviteAsync(new InviteForm { Name = "Sara Al-Qahtani", Email = KEPT, ConfirmedPersonId = _sara }, Ct);
        await Server.Api<IInviteService>(new CookieContainer()).AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        _sentBefore = Outbox.Sent.Count;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_request_sends_nothing_and_the_log_alone_says_why()
    {
        await SignInAsync(SARA with { Email = TAKEN });

        await RequestAsync();

        Assert.Equal(0, SentCount);
        Assert.True(Server.Log.Has($"Password reset email to PersonId={_sara} not sent, the sign-in provider last gave another email"));
    }

    [Fact]
    public async Task A_link_already_sent_stops_working()
    {
        await RequestAsync();
        await SignInAsync(SARA with { Email = TAKEN });

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => Server.Api<IPasswordResetService>(new CookieContainer()).OpenAsync(Outbox.LastTokenTo(KEPT), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, ResetAsync);

        await SignInWithPasswordAsync(InviteTests.INVITED_PASSWORD);
    }

    [Fact]
    public async Task A_link_stops_working_when_the_provider_gives_another_email_during_the_reset()
    {
        await RequestAsync();
        RivalChange noting = new($"SELECT 1 FROM people WHERE id = {_sara} FOR UPDATE",
            db => db.People.Where(person => person.Id == _sara).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.ProviderEmail, TAKEN), Ct));
        Refusal? outcome = null;

        await noting.GoFirstAsync(Server, async () => outcome = await TestWorkspace.OutcomeAsync(ResetAsync));

        Assert.Equal(Refusal.InvalidPasswordResetLink, outcome);
    }

    [Fact]
    public async Task An_email_the_provider_writes_in_capitals_is_the_same_one()
    {
        await SignInAsync(SARA with { Email = "Sara@AlNoor.example" });

        await RequestAsync();

        await ResetAsync();
    }

    [Fact]
    public async Task After_a_change_of_provider_the_kept_email_gets_links_again()
    {
        await SignInAsync(SARA with { Email = TAKEN });
        await using (HasanaDbContext db = Server.OpenDatabase())
            await db.SignInProviders.ExecuteUpdateAsync(setters => setters.SetProperty(provider => provider.Issuer, "https://old.example"), Ct);
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);

        await RequestAsync();

        await ResetAsync();
    }

    private async Task<long> SignInAsync(ProviderAccount account) => (await Server.SignInThroughProviderAsync(new CookieContainer(), account))!.Id;

    private Task SignInWithPasswordAsync(string password) =>
        Server.Api<ISignInService>(new CookieContainer()).SignInAsync(new PasswordSignIn { Email = KEPT, Password = password }, Ct);

    private Task RequestAsync() => Server.RequestPasswordResetAsync(KEPT);

    private Task ResetAsync() =>
        Server.Api<IPasswordResetService>(new CookieContainer()).ResetAsync(new PasswordResetForm { Token = Outbox.LastTokenTo(KEPT), Password = NEW_PASSWORD }, Ct);
}
