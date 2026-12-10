using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.Localisation;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;

namespace Hasana.Server.Apis.Tests;

public sealed class PasswordResetTests(PostgresContainer postgres)
{
    private const string NEW_PASSWORD = "a brand new passphrase";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_email_a_password_cannot_be_reset()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        await InviteTests.SignedInAdminAsync(server);

        Assert.False((await server.Api<ISignInService>().GetStateAsync(Ct)).CanResetPassword);
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = SetupTests.ADMIN_EMAIL }, Ct));
        Assert.Equal(Refusal.EmailNotSetUp, refusal.Reason);
    }

    [Fact]
    public async Task A_member_resets_their_password_from_the_emailed_link_and_is_signed_in()
    {
        Outbox outbox = new();
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));
        await InviteTests.SignedInAdminAsync(server);
        Assert.True((await server.Api<ISignInService>().GetStateAsync(Ct)).CanResetPassword);

        await server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = SetupTests.ADMIN_EMAIL }, Ct);
        CookieContainer browser = new();
        await server.Api<IPasswordResetService>(browser).ResetAsync(Reset(outbox.LastTokenTo("huda@alnoor.example")), Ct);

        Assert.Equal("Huda Al-Harbi", (await server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person?.Name);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(new PasswordSignIn { Email = SetupTests.ADMIN_EMAIL, Password = SetupTests.PASSWORD }, Ct));
        await signIn.SignInAsync(new PasswordSignIn { Email = SetupTests.ADMIN_EMAIL, Password = NEW_PASSWORD }, Ct);
    }

    [Fact]
    public async Task The_reset_email_is_in_the_members_language_not_the_workspace_default()
    {
        Outbox outbox = new();
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));
        SentInvite sent = await (await InviteTests.SignedInAdminAsync(server)).InviteAsync(InviteTests.Form(), Ct);
        await server.Api<IInviteService>().AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        IPasswordResetService reset = server.Api<IPasswordResetService>();

        await reset.RequestAsync(new PasswordResetRequest { Email = InviteTests.INVITED_EMAIL }, Ct);
        await reset.RequestAsync(new PasswordResetRequest { Email = SetupTests.ADMIN_EMAIL }, Ct);

        Assert.Equal("دعتك Al-Noor Studio إلى Hasana", outbox.Sent[0].Subject);
        Assert.Equal("Reset your Hasana password", outbox.Sent[1].Subject);
        Assert.Contains("Hello Omar Haddad,", outbox.Sent[1].Body);
        Assert.Equal("إعادة تعيين كلمة مرور Hasana", outbox.Sent[2].Subject);
    }

    [Fact]
    public async Task A_member_who_picks_another_language_gets_their_emails_in_it()
    {
        Outbox outbox = new();
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));
        CookieContainer browser = new();
        SentInvite sent = await (await InviteTests.SignedInAdminAsync(server)).InviteAsync(InviteTests.Form(), Ct);
        await server.Api<IInviteService>(browser).AcceptAsync(InviteTests.Accept(sent.Token), Ct);

        await server.Api<IPersonLanguageService>(browser).SaveAsync(Language.ARABIC, Ct);
        await server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = InviteTests.INVITED_EMAIL }, Ct);

        Assert.Equal("إعادة تعيين كلمة مرور Hasana", outbox.Sent.Last().Subject);
    }

    [Fact]
    public async Task An_email_without_a_password_account_gets_no_email_and_the_asker_is_not_told()
    {
        Outbox outbox = new();
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));
        await (await InviteTests.SignedInAdminAsync(server)).InviteAsync(InviteTests.Form(), Ct);
        IPasswordResetService reset = server.Api<IPasswordResetService>();

        await reset.RequestAsync(new PasswordResetRequest { Email = "nobody@alnoor.example" }, Ct);
        await reset.RequestAsync(new PasswordResetRequest { Email = InviteTests.INVITED_EMAIL }, Ct);

        Assert.DoesNotContain(outbox.Sent, email => email.Subject.Contains("Reset", StringComparison.Ordinal) || email.To == "nobody@alnoor.example");
        Assert.Single(outbox.Sent);
    }

    [Fact]
    public async Task A_reset_link_works_once_and_for_an_hour()
    {
        Outbox outbox = new();
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));
        await InviteTests.SignedInAdminAsync(server);
        IPasswordResetService reset = server.Api<IPasswordResetService>();
        await reset.RequestAsync(new PasswordResetRequest { Email = SetupTests.ADMIN_EMAIL }, Ct);
        string used = outbox.LastTokenTo("huda@alnoor.example");
        await reset.ResetAsync(Reset(used), Ct);
        await reset.RequestAsync(new PasswordResetRequest { Email = SetupTests.ADMIN_EMAIL }, Ct);
        string expired = outbox.LastTokenTo("huda@alnoor.example");

        server.Clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(Refusal.InvalidPasswordResetLink, (await Assert.ThrowsAsync<RefusedException>(() => reset.ResetAsync(Reset(used), Ct))).Reason);
        Assert.Equal(Refusal.InvalidPasswordResetLink, (await Assert.ThrowsAsync<RefusedException>(() => reset.ResetAsync(Reset(expired), Ct))).Reason);
    }

    [Fact]
    public async Task The_new_password_needs_14_characters()
    {
        Outbox outbox = new();
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));
        await InviteTests.SignedInAdminAsync(server);
        IPasswordResetService reset = server.Api<IPasswordResetService>();
        await reset.RequestAsync(new PasswordResetRequest { Email = SetupTests.ADMIN_EMAIL }, Ct);
        string token = outbox.LastTokenTo("huda@alnoor.example");

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => reset.ResetAsync(new PasswordResetForm { Token = token, Password = "13 characters" }, Ct));

        Assert.Equal(Refusal.ShortPassword, refusal.Reason);
        await reset.ResetAsync(Reset(token), Ct);
    }

    private static PasswordResetForm Reset(string token) => new() { Token = token, Password = NEW_PASSWORD };
}
