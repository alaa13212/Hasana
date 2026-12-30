using System.Net;
using System.Text.Json;
using Hasana.Application.Email;
using Hasana.Application.Invites;
using Hasana.Application.Jobs;
using Hasana.Application.Localisation;
using Hasana.Application.PasswordResets;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Jobs;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.PasswordResets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class PasswordResetTests(PostgresContainer postgres)
{
    private const string NEW_PASSWORD = "a brand new passphrase";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_email_a_password_cannot_be_reset()
    {
        await using HasanaSession server = postgres.SharedSession();

        Assert.False((await server.Api<ISignInService>().GetStateAsync(Ct)).CanResetPassword);
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = SetupTests.ADMIN_EMAIL }, Ct));
        Assert.Equal(Refusal.EmailNotSetUp, refusal.Reason);
    }

    [Fact]
    public async Task A_member_resets_their_password_from_the_emailed_link_and_is_signed_in()
    {
        HasanaSession server = postgres.EmailSession();
        Outbox outbox = server.Outbox;
        await using HasanaSession lease = server;
        string email = await AddMemberAsync(server, ("Omar Haddad", Language.ARABIC));
        Assert.True((await server.Api<ISignInService>().GetStateAsync(Ct)).CanResetPassword);

        await server.RequestPasswordResetAsync(email);
        CookieContainer browser = new();
        await server.Api<IPasswordResetService>(browser).ResetAsync(Reset(outbox.LastTokenTo(email)), Ct);

        Assert.Equal("Omar Haddad", (await server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person?.Name);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());
        await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(new PasswordSignIn { Email = email, Password = InviteTests.INVITED_PASSWORD }, Ct));
        await signIn.SignInAsync(new PasswordSignIn { Email = email, Password = NEW_PASSWORD }, Ct);
    }

    [Fact]
    public async Task The_reset_email_is_in_the_members_language_not_the_workspace_default()
    {
        HasanaSession server = postgres.EmailSession();
        Outbox outbox = server.Outbox;
        await using HasanaSession lease = server;
        string englishEmail = await AddMemberAsync(server, ("Omar Haddad", Language.ENGLISH));
        string arabicEmail = await AddMemberAsync(server, ("Huda Karim", Language.ARABIC));

        await server.RequestPasswordResetAsync(englishEmail);
        await server.RequestPasswordResetAsync(arabicEmail);

        IReadOnlyList<EmailMessage> englishSent = outbox.SentTo(englishEmail);
        IReadOnlyList<EmailMessage> arabicSent = outbox.SentTo(arabicEmail);
        Assert.Equal("دعتك \u2068Al-Noor Studio\u2069 إلى Hasana", englishSent[0].Subject);
        Assert.Equal("Reset your Hasana password", englishSent[1].Subject);
        Assert.StartsWith("Hello \u2068Omar Haddad\u2069,", englishSent[1].Body, StringComparison.Ordinal);
        Assert.Equal("إعادة تعيين كلمة مرور Hasana", arabicSent[1].Subject);
    }

    [Theory]
    [InlineData("en", "هدى كريم", "Hello \u2068هدى كريم\u2069,", "sign in to \u2068Al-Noor Studio\u2069 on")]
    [InlineData("ar", "Omar Haddad", "مرحبًا \u2068Omar Haddad\u2069،", "إلى \u2068Al-Noor Studio\u2069 على")]
    public async Task An_email_isolates_a_name_in_the_other_language(string code, string name, string greeting, string organisation)
    {
        HasanaSession server = postgres.EmailSession();
        Outbox outbox = server.Outbox;
        await using HasanaSession lease = server;
        string email = await AddMemberAsync(server, (name, Language.Find(code)!));

        await server.RequestPasswordResetAsync(email);

        EmailMessage sent = outbox.SentTo(email)[^1];
        Assert.StartsWith(greeting, sent.Body, StringComparison.Ordinal);
        Assert.Contains(organisation, sent.Body, StringComparison.Ordinal);
        Assert.Contains($"<p>{greeting}</p>", sent.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_member_who_picks_another_language_gets_their_emails_in_it()
    {
        HasanaSession server = postgres.EmailSession();
        Outbox outbox = server.Outbox;
        await using HasanaSession lease = server;
        CookieContainer browser = new();
        string email = UniqueEmail();
        SentInvite sent = await server.Api<IInviteService>(postgres.NewAdminBrowser()).InviteAsync(InviteTests.Form(form => form.Email = email), Ct);
        await server.Api<IInviteService>(browser).AcceptAsync(InviteTests.Accept(sent.Token), Ct);

        await server.Api<IPersonLanguageService>(browser).SaveAsync(Language.ARABIC, Ct);
        await server.RequestPasswordResetAsync(email);

        Assert.Equal("إعادة تعيين كلمة مرور Hasana", outbox.SentTo(email).Last().Subject);
    }

    [Fact]
    public async Task An_email_without_a_password_account_gets_no_email_and_the_asker_is_not_told()
    {
        HasanaSession server = postgres.EmailSession();
        Outbox outbox = server.Outbox;
        await using HasanaSession lease = server;
        string invitedEmail = UniqueEmail();
        string nobodyEmail = UniqueEmail();
        await server.Api<IInviteService>(postgres.NewAdminBrowser()).InviteAsync(InviteTests.Form(form => form.Email = invitedEmail), Ct);

        await server.RequestPasswordResetAsync(nobodyEmail);
        await server.RequestPasswordResetAsync(invitedEmail);

        Assert.Empty(outbox.SentTo(nobodyEmail));
        Assert.DoesNotContain(outbox.SentTo(invitedEmail), email => email.Subject.Contains("Reset", StringComparison.Ordinal));
        Assert.Single(outbox.SentTo(invitedEmail));
    }

    [Fact]
    public async Task A_deactivated_person_gets_no_email_and_the_asker_is_not_told()
    {
        await using HasanaSession server = postgres.EmailSession();
        string email = await AddMemberAsync(server, ("Omar Haddad", Language.ENGLISH));
        int sentBefore = server.Outbox.SentTo(email).Count;
        await using HasanaDbContext db = server.OpenDatabase();
        await server.Api<IPersonService>(postgres.NewAdminBrowser()).DeactivateAsync(await db.People.Where(person => person.Email == email).Select(person => person.Id).SingleAsync(Ct), Ct);

        await server.RequestPasswordResetAsync(email);

        Assert.Equal(sentBefore, server.Outbox.SentTo(email).Count);
        Assert.False(await db.PasswordResets.AnyAsync(reset => reset.Person.Email == email, Ct));
    }

    [Fact]
    public async Task A_request_does_the_same_work_whether_or_not_the_email_has_a_password_account()
    {
        await using HasanaSession server = postgres.EmailSession();
        string email = await AddMemberAsync(server, ("Omar Haddad", Language.ENGLISH));
        int sentBefore = server.Outbox.Sent.Count;
        QueryCount statements = new();
        server.Intercept(statements);

        string nobody = UniqueEmail();
        IReadOnlyList<string> known = await statements.StatementsOfAsync(() => AskAsync(server, email));
        IReadOnlyList<string> unknown = await statements.StatementsOfAsync(() => AskAsync(server, nobody));
        IReadOnlyList<string> knownAgain = await statements.StatementsOfAsync(() => AskAsync(server, email));
        IReadOnlyList<string> unknownAgain = await statements.StatementsOfAsync(() => AskAsync(server, nobody));

        Assert.NotEmpty(known);
        Assert.All([unknown, knownAgain, unknownAgain], sent => Assert.Equal(known, sent));
        Assert.Equal(sentBefore, server.Outbox.Sent.Count);
    }

    [Fact]
    public async Task A_queued_request_holds_the_email_and_when_it_was_asked_alone()
    {
        await using HasanaSession server = postgres.EmailSession();
        string email = UniqueEmail();

        await AskAsync(server, email);

        await using HasanaDbContext db = server.OpenDatabase();
        Job job = await db.Jobs.SingleAsync(queued => queued.Type == JobRunner<SendPasswordReset>.Type, Ct);
        Dictionary<string, JsonElement> payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(job.Payload)!;
        Assert.Equal(["AskedAt", "Email"], payload.Keys.Order());
        Assert.Equal(email, payload["Email"].GetString());
        Assert.Equal(server.Clock.GetUtcNow(), payload["AskedAt"].GetDateTimeOffset());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Of_many_requests_at_once_for_one_email_one_waits(bool hasAccount)
    {
        await using HasanaSession server = postgres.EmailSession();
        string email = hasAccount ? await AddMemberAsync(server, ("Omar Haddad", Language.ENGLISH)) : UniqueEmail();

        await Task.WhenAll(Enumerable.Range(0, 10).Select(index => AskAsync(server, index % 2 == 0 ? email : email.ToUpperInvariant())));
        await AskAsync(server, UniqueEmail());

        await using HasanaDbContext db = server.OpenDatabase();
        List<Job> waiting = await db.Jobs.Where(queued => queued.Type == JobRunner<SendPasswordReset>.Type).ToListAsync(Ct);
        Assert.Equal(2, waiting.Count);
        Assert.Single(waiting, job => job.Payload.Contains(email, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_request_made_again_keeps_its_place_before_those_of_others()
    {
        await using HasanaSession server = postgres.EmailSession();
        string first = UniqueEmail();
        await AskAsync(server, first);
        server.Clock.Advance(TimeSpan.FromMinutes(1));
        await AskAsync(server, UniqueEmail());
        server.Clock.Advance(TimeSpan.FromMinutes(1));

        await AskAsync(server, first);

        await using HasanaDbContext db = server.OpenDatabase();
        Job next = await db.Jobs.Where(queued => queued.Type == JobRunner<SendPasswordReset>.Type).OrderBy(queued => queued.RunAt).FirstAsync(Ct);
        Assert.Contains(first, next.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Finding_the_request_that_waits_does_not_read_all_jobs()
    {
        await using HasanaSession server = postgres.EmailSession();
        QueryCount queries = new();
        server.Intercept(queries);

        Assert.NotEqual(0, await queries.OfAsync(() => AskAsync(server, UniqueEmail())));

        Assert.NotEqual(0, queries.OfTable("jobs"));
        Assert.Empty(await queries.WholeReadsAsync(server.Database, "jobs"));
    }

    [Fact]
    public async Task A_reset_link_works_once_and_for_an_hour()
    {
        HasanaSession server = postgres.EmailSession();
        Outbox outbox = server.Outbox;
        await using HasanaSession lease = server;
        string email = await AddMemberAsync(server, ("Omar Haddad", Language.ENGLISH));
        IPasswordResetService reset = server.Api<IPasswordResetService>();
        await server.RequestPasswordResetAsync(email);
        string used = outbox.LastTokenTo(email);
        await reset.ResetAsync(Reset(used), Ct);
        await server.RequestPasswordResetAsync(email);
        string expired = outbox.LastTokenTo(email);
        Assert.False((await reset.OpenAsync(expired, Ct)).HasAuthenticatorCode);

        server.Clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(Refusal.InvalidPasswordResetLink, (await Assert.ThrowsAsync<RefusedException>(() => reset.OpenAsync(used, Ct))).Reason);
        Assert.Equal(Refusal.InvalidPasswordResetLink, (await Assert.ThrowsAsync<RefusedException>(() => reset.OpenAsync(expired, Ct))).Reason);
        Assert.Equal(Refusal.InvalidPasswordResetLink, (await Assert.ThrowsAsync<RefusedException>(() => reset.ResetAsync(Reset(used), Ct))).Reason);
        Assert.Equal(Refusal.InvalidPasswordResetLink, (await Assert.ThrowsAsync<RefusedException>(() => reset.ResetAsync(Reset(expired), Ct))).Reason);
    }

    [Fact]
    public async Task The_new_password_needs_14_characters()
    {
        HasanaSession server = postgres.EmailSession();
        Outbox outbox = server.Outbox;
        await using HasanaSession lease = server;
        string email = await AddMemberAsync(server, ("Omar Haddad", Language.ENGLISH));
        IPasswordResetService reset = server.Api<IPasswordResetService>();
        await server.RequestPasswordResetAsync(email);
        string token = outbox.LastTokenTo(email);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => reset.ResetAsync(new PasswordResetForm { Token = token, Password = "13 characters" }, Ct));

        Assert.Equal(Refusal.ShortPassword, refusal.Reason);
        await reset.ResetAsync(Reset(token), Ct);
    }

    private static Task AskAsync(HasanaSession server, string email) =>
        server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = email }, Ct);

    private async Task<string> AddMemberAsync(HasanaSession server, (string Name, Language Language) member)
    {
        string email = UniqueEmail();
        SentInvite sent = await server.Api<IInviteService>(postgres.NewAdminBrowser())
            .InviteAsync(new InviteForm { Name = member.Name, Email = email }, Ct);
        await server.Api<IInviteService>().AcceptAsync(new AcceptInviteForm
        {
            Token = sent.Token,
            Password = InviteTests.INVITED_PASSWORD,
            Language = member.Language,
        }, Ct);
        return email;
    }

    private string UniqueEmail() => $"reset.{postgres.NextUniqueId()}@alnoor.example";

    private static PasswordResetForm Reset(string token) => new() { Token = token, Password = NEW_PASSWORD };
}
