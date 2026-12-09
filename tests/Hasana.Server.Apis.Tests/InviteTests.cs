using System.Net;
using Hasana.Application.Email;
using Hasana.Application.Invites;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;

namespace Hasana.Server.Apis.Tests;

public sealed class InviteTests(PostgresContainer postgres)
{
    public const string INVITED_EMAIL = "omar@alnoor.example";
    public const string INVITED_PASSWORD = "a long and memorable passphrase";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_email_the_workspace_admin_copies_the_link_and_the_invited_person_sets_a_password()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        IInviteService admin = await SignedInAdminAsync(server);

        SentInvite sent = await admin.InviteAsync(Form(), Ct);

        Assert.False(sent.IsEmailed);
        CookieContainer omarsBrowser = new();
        IInviteService invite = server.Api<IInviteService>(omarsBrowser);
        Assert.Equal(new InviteDetails("Al-Noor Studio", "Omar Haddad", INVITED_EMAIL), await invite.OpenAsync(sent.Token, Ct));
        await invite.AcceptAsync(Accept(sent.Token), Ct);
        SignedInPerson? omar = (await server.Api<ISignInService>(omarsBrowser).GetStateAsync(Ct)).Person;
        Assert.Equal("Omar Haddad", omar?.Name);
        Assert.False(omar?.IsWorkspaceAdmin);
        Assert.Empty(await admin.ListAsync(Ct));
    }

    [Fact]
    public async Task The_invited_person_signs_in_with_their_new_password()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        SentInvite sent = await (await SignedInAdminAsync(server)).InviteAsync(Form(), Ct);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(new PasswordSignIn { Email = INVITED_EMAIL, Password = INVITED_PASSWORD }, Ct));
        await server.Api<IInviteService>().AcceptAsync(Accept(sent.Token), Ct);
        await signIn.SignInAsync(new PasswordSignIn { Email = INVITED_EMAIL, Password = INVITED_PASSWORD }, Ct);

        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task With_email_the_invite_is_emailed_in_the_workspace_default_language()
    {
        Outbox outbox = new();
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));
        IInviteService admin = await SignedInAdminAsync(server);

        SentInvite sent = await admin.InviteAsync(Form(), Ct);

        Assert.True(sent.IsEmailed);
        EmailMessage email = Assert.Single(outbox.Sent);
        Assert.Equal(INVITED_EMAIL, email.To);
        Assert.Equal("دعتك Al-Noor Studio إلى Hasana", email.Subject);
        Assert.Contains($"{Outbox.PUBLIC_URL}{InviteLink.PathOf(sent.Token)}", email.Body);
        Assert.Equal(sent.Token, outbox.LastTokenTo(INVITED_EMAIL));
    }

    [Fact]
    public async Task When_the_email_cannot_be_sent_the_link_can_still_be_copied()
    {
        Outbox outbox = new() { ShouldFail = true };
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));

        SentInvite sent = await (await SignedInAdminAsync(server)).InviteAsync(Form(), Ct);

        Assert.False(sent.IsEmailed);
        Assert.Equal("Omar Haddad", (await server.Api<IInviteService>().OpenAsync(sent.Token, Ct)).Name);
    }

    [Fact]
    public async Task An_invite_expires_unused_after_7_days()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        IInviteService admin = await SignedInAdminAsync(server);
        SentInvite sent = await admin.InviteAsync(Form(), Ct);
        IInviteService invite = server.Api<IInviteService>();

        server.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        await invite.OpenAsync(sent.Token, Ct);
        Assert.False(Assert.Single(await admin.ListAsync(Ct)).IsExpired);

        server.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(Refusal.InviteExpired, (await Assert.ThrowsAsync<RefusedException>(() => invite.OpenAsync(sent.Token, Ct))).Reason);
        Assert.Equal(Refusal.InviteExpired, (await Assert.ThrowsAsync<RefusedException>(() => invite.AcceptAsync(Accept(sent.Token), Ct))).Reason);
        WaitingInvite waiting = Assert.Single(await admin.ListAsync(Ct));
        Assert.True(waiting.IsExpired);
        Assert.Equal(HasanaServer.START + TimeSpan.FromDays(7), waiting.ExpiresAt);
    }

    [Fact]
    public async Task A_resent_invite_gets_a_fresh_link_good_for_7_more_days_and_the_old_link_stops_working()
    {
        Outbox outbox = new();
        await using HasanaServer server = new(await postgres.CreateDatabaseAsync(), HasanaServer.Email(outbox));
        IInviteService admin = await SignedInAdminAsync(server);
        SentInvite first = await admin.InviteAsync(Form(), Ct);
        server.Clock.Advance(TimeSpan.FromDays(8));

        SentInvite resent = await admin.ResendAsync(first.Id, Ct);

        Assert.Equal(first.Id, resent.Id);
        Assert.Equal(2, outbox.Sent.Count);
        Assert.Equal(resent.Token, outbox.LastTokenTo(INVITED_EMAIL));
        IInviteService invite = server.Api<IInviteService>();
        Assert.Equal(Refusal.InvalidInviteLink, (await Assert.ThrowsAsync<RefusedException>(() => invite.OpenAsync(first.Token, Ct))).Reason);
        server.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        await invite.AcceptAsync(Accept(resent.Token), Ct);
    }

    [Fact]
    public async Task Inviting_the_same_email_again_resends_the_one_invite()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        IInviteService admin = await SignedInAdminAsync(server);
        SentInvite first = await admin.InviteAsync(Form(), Ct);

        SentInvite second = await admin.InviteAsync(Form(form => form.Email = " OMAR@alnoor.example"), Ct);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(INVITED_EMAIL, Assert.Single(await admin.ListAsync(Ct)).Email);
    }

    [Fact]
    public async Task Inviting_someone_again_keeps_the_name_they_already_have()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        IInviteService admin = await SignedInAdminAsync(server);
        await admin.InviteAsync(Form(), Ct);

        SentInvite second = await admin.InviteAsync(Form(form => form.Name = "Omar H."), Ct);

        Assert.Equal("Omar Haddad", (await server.Api<IInviteService>().OpenAsync(second.Token, Ct)).Name);
        Assert.Equal("Omar Haddad", Assert.Single(await admin.ListAsync(Ct)).Name);
    }

    [Fact]
    public async Task An_accepted_invite_link_cannot_be_used_again()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        IInviteService admin = await SignedInAdminAsync(server);
        SentInvite sent = await admin.InviteAsync(Form(), Ct);
        IInviteService invite = server.Api<IInviteService>();
        await invite.AcceptAsync(Accept(sent.Token), Ct);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => invite.AcceptAsync(Accept(sent.Token, "someone else's passphrase"), Ct));

        Assert.Equal(Refusal.InvalidInviteLink, refusal.Reason);
        Assert.Equal(Refusal.UnknownInvite, (await Assert.ThrowsAsync<RefusedException>(() => admin.ResendAsync(sent.Id, Ct))).Reason);
    }

    [Fact]
    public async Task The_new_password_needs_14_characters_and_no_other_rule()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        SentInvite sent = await (await SignedInAdminAsync(server)).InviteAsync(Form(), Ct);
        IInviteService invite = server.Api<IInviteService>();

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => invite.AcceptAsync(Accept(sent.Token, "13 characters"), Ct));
        Assert.Equal(Refusal.ShortPassword, refusal.Reason);

        await invite.AcceptAsync(Accept(sent.Token, "aaaaaaaaaaaaaa"), Ct);
    }

    [Fact]
    public async Task Inviting_someone_who_already_has_a_password_account_is_refused()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        IInviteService admin = await SignedInAdminAsync(server);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            admin.InviteAsync(Form(form => form.Email = SetupTests.ADMIN_EMAIL), Ct));

        Assert.Equal(Refusal.AlreadyHasPasswordAccount, refusal.Reason);
    }

    [Fact]
    public async Task Only_a_workspace_admin_invites()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        SentInvite sent = await (await SignedInAdminAsync(server)).InviteAsync(Form(), Ct);
        CookieContainer omarsBrowser = new();
        IInviteService omar = server.Api<IInviteService>(omarsBrowser);
        await omar.AcceptAsync(Accept(sent.Token), Ct);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => omar.InviteAsync(Form(form => form.Email = "sara@alnoor.example"), Ct));

        Assert.Equal(Refusal.NotWorkspaceAdmin, refusal.Reason);
        Assert.Equal(Refusal.NotWorkspaceAdmin, (await Assert.ThrowsAsync<RefusedException>(() => omar.ListAsync(Ct))).Reason);
    }

    [Theory]
    [InlineData("", INVITED_EMAIL, Refusal.MissingName)]
    [InlineData("Omar Haddad", "omar at alnoor", Refusal.InvalidEmail)]
    public async Task An_invite_needs_a_name_and_an_email(string name, string email, Refusal expected)
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        IInviteService admin = await SignedInAdminAsync(server);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => admin.InviteAsync(new InviteForm { Name = name, Email = email }, Ct));

        Assert.Equal(expected, refusal.Reason);
        Assert.Empty(await admin.ListAsync(Ct));
    }

    /// <summary>The invite service of a browser signed in as the first workspace admin of a set-up install.</summary>
    internal static async Task<IInviteService> SignedInAdminAsync(HasanaServer server)
    {
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);
        return server.Api<IInviteService>(browser);
    }

    /// <summary>The workspace admin's invite of Omar Haddad, then changed by <paramref name="change" />.</summary>
    internal static InviteForm Form(Action<InviteForm>? change = null)
    {
        InviteForm form = new() { Name = "Omar Haddad", Email = INVITED_EMAIL };
        change?.Invoke(form);
        return form;
    }

    /// <summary>Omar accepting the invite behind <paramref name="token" />, reading Hasana in English.</summary>
    internal static AcceptInviteForm Accept(string token, string password = INVITED_PASSWORD) =>
        new() { Token = token, Password = password, Language = Language.ENGLISH };
}
