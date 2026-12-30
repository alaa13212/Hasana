using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class AdminSignInLinkTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_admin_link_command_prints_a_link_that_signs_the_first_workspace_admin_in_once()
    {
        await using HasanaSession server = postgres.SharedSession();

        (int exitCode, string token) = await IssueAsync(server);
        ISignInService browser = server.Api<ISignInService>(new CookieContainer());
        await browser.SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct);
        RefusedException again = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<ISignInService>(new CookieContainer()).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct));

        Assert.Equal(ExitCodes.SUCCESS, exitCode);
        SignedInPerson? admin = (await browser.GetStateAsync(Ct)).Person;
        Assert.Equal("Huda Al-Harbi", admin?.Name);
        Assert.True(admin?.IsWorkspaceAdmin);
        Assert.Equal(Refusal.InvalidAdminSignInLink, again.Reason);
    }

    [Fact]
    public async Task The_admin_link_command_prints_the_whole_link_on_the_Hasana_address_it_is_given()
    {
        await using HasanaSession server = postgres.SharedSession();
        StringWriter output = new();

        int exitCode = await server.RunAdminLinkAsync(output, SetupTests.ADMIN_EMAIL, "https://hasana.alnoor.example/");

        Assert.Equal(ExitCodes.SUCCESS, exitCode);
        string link = output.ToString().Split('\n', StringSplitOptions.TrimEntries).Single(line => line.StartsWith("https://", StringComparison.Ordinal));
        string prefix = $"https://hasana.alnoor.example/{OpenedAdminSignInLink.PATH}";
        Assert.StartsWith(prefix, link);
        ISignInService browser = server.Api<ISignInService>(new CookieContainer());
        await browser.SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = link[prefix.Length..] }, Ct);
        Assert.True((await browser.GetStateAsync(Ct)).Person?.IsWorkspaceAdmin);
    }

    [Fact]
    public async Task An_admin_link_does_not_sign_in_an_admin_who_has_been_deactivated()
    {
        await using HasanaSession server = postgres.SharedSession();
        string email = $"deactivated.admin.{postgres.NextUniqueId()}@alnoor.example";
        await using (HasanaDbContext db = server.OpenDatabase())
        {
            db.People.Add(new Person { Name = "Deactivated Admin", Email = email, IsWorkspaceAdmin = true, CreatedAt = HasanaServer.START });
            await db.SaveChangesAsync(Ct);
        }

        (_, string token) = await IssueAsync(server, email);
        await using (HasanaDbContext db = server.OpenDatabase())
            await db.People.Where(person => person.Email == email).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, server.Clock.GetUtcNow()), Ct);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<ISignInService>(new CookieContainer()).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct));

        Assert.Equal(Refusal.InvalidAdminSignInLink, refusal.Reason);
    }

    [Fact]
    public async Task An_admin_link_unused_for_an_hour_has_expired()
    {
        await using HasanaSession server = postgres.SharedSession();
        (_, string token) = await IssueAsync(server);

        server.Clock.Advance(TimeSpan.FromHours(1));

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<ISignInService>(new CookieContainer()).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct));
        Assert.Equal(Refusal.InvalidAdminSignInLink, refusal.Reason);
    }

    [Fact]
    public async Task An_admin_link_signs_in_while_password_sign_in_is_off_and_the_provider_is_down()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await SignInProviderTests.ConnectAsync(server, admin);
        await SignInProviderTests.TurnPasswordSignInOffAsync(server, admin);
        server.Provider.IsDown = true;

        (_, string token) = await IssueAsync(server, SetupTests.ADMIN_EMAIL);
        ISignInService browser = server.Api<ISignInService>(new CookieContainer());
        await browser.SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct);

        Assert.True((await browser.GetStateAsync(Ct)).Person?.IsWorkspaceAdmin);
        server.Clock.Advance(SessionRecheck.INTERVAL);
        Assert.True((await browser.GetStateAsync(Ct)).Person?.IsWorkspaceAdmin);
    }

    [Theory]
    [InlineData("nobody@alnoor.example")]
    [InlineData("sara@alnoor.example")]
    public async Task The_admin_link_command_fails_for_an_email_no_workspace_admin_has(string email)
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await SignInProviderTests.ConnectAsync(server, admin);
        await server.SignInThroughProviderAsync(new CookieContainer(), new ProviderAccount("sara", "sara@alnoor.example"));

        StringWriter output = new();
        int exitCode = await server.RunAdminLinkAsync(output, email);

        Assert.Equal(ExitCodes.FAILURE, exitCode);
        Assert.Equal($"No active workspace admin has the email {email}.{Environment.NewLine}", output.ToString());
    }

    [Fact]
    public async Task Without_an_email_the_admin_link_command_passes_over_a_deactivated_admin_and_says_when_nobody_is_left()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        TestWorkspace.Member noor = await workspace.AddAdminAsync("Noor Saleh");
        await DeactivateDirectlyAsync(workspace, workspace.Admin.Id);
        StringWriter output = new();

        Assert.Equal(ExitCodes.SUCCESS, await workspace.Server.RunAdminLinkAsync(output));

        Assert.Contains(noor.Email, output.ToString());
        await DeactivateDirectlyAsync(workspace, noor.Id);
        StringWriter nobody = new();
        Assert.Equal(ExitCodes.FAILURE, await workspace.Server.RunAdminLinkAsync(nobody));
        Assert.Equal($"Hasana has no active workspace admin. Give the email of an active person to make them one.{Environment.NewLine}", nobody.ToString());
    }

    /// <summary>Signs the first workspace admin in to <paramref name="browser" /> with an admin sign-in link, in place of the session it had.</summary>
    internal static async Task SignInAsync(HasanaSession server, CookieContainer browser)
    {
        string path = string.Empty;
        await server.RunAsync(async () =>
        {
            await using AsyncServiceScope scope = server.Services.CreateAsyncScope();
            path = (await scope.ServiceProvider.GetRequiredService<IAdminSignInLinkService>().IssueAsync(null, Ct))!.Path;
        });
        await server.Api<ISignInService>(browser).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = path[(OpenedAdminSignInLink.PATH.Length + 1)..] }, Ct);
    }

    /// <summary>Runs <c>admin-link</c> as the image would, and returns its exit code and the token of the link it printed.</summary>
    internal static async Task<(int ExitCode, string Token)> IssueAsync(HasanaSession server, string? email = null)
    {
        StringWriter output = new();
        int exitCode = await server.RunAdminLinkAsync(output, email is null ? [] : [email]);
        string path = output.ToString().Split('\n', StringSplitOptions.TrimEntries).Single(line => line.StartsWith('/'));
        Assert.StartsWith($"/{OpenedAdminSignInLink.PATH}", path);
        return (exitCode, path[(OpenedAdminSignInLink.PATH.Length + 1)..]);
    }

    private static async Task DeactivateDirectlyAsync(TestWorkspace workspace, long personId)
    {
        await using HasanaDbContext db = workspace.OpenDatabase();
        await db.People.Where(person => person.Id == personId).ExecuteUpdateAsync(update => update.SetProperty(person => person.DeactivatedAt, workspace.Server.Clock.GetUtcNow()), Ct);
    }
}
