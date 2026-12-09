using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class SetupTests(PostgresContainer postgres)
{
    public const string ADMIN_EMAIL = "Huda@AlNoor.example";
    public const string PASSWORD = "correct horse battery staple";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_fresh_install_is_not_set_up_and_nobody_is_signed_in()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);

        SignInState state = await server.Api<ISignInService>().GetStateAsync(Ct);

        Assert.False(state.IsSetUp);
        Assert.Null(state.Person);
    }

    [Fact]
    public async Task Setup_signs_the_first_workspace_admin_in()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        CookieContainer browser = new();

        await server.Api<ISetupService>(browser).SetUpAsync(Form(), Ct);

        SignInState state = await server.Api<ISignInService>(browser).GetStateAsync(Ct);
        Assert.True(state.IsSetUp);
        Assert.Equal("Huda Al-Harbi", state.Person?.Name);
        Assert.True(state.Person?.IsWorkspaceAdmin);
        Assert.Null((await server.Api<ISignInService>().GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task Setup_stores_the_organisation_settings_in_the_database()
    {
        string database = await postgres.CreateDatabaseAsync();
        await using HasanaServer server = new(database);

        await server.Api<ISetupService>().SetUpAsync(Form(form => form.WorkWeek = [DayOfWeek.Monday, DayOfWeek.Sunday, DayOfWeek.Monday]), Ct);

        await using HasanaDbContext db = TestDatabase.Open(database);
        Organisation organisation = await db.Organisations.SingleAsync(Ct);
        Assert.Equal("Al-Noor Studio", organisation.Name);
        Assert.Equal("Asia/Riyadh", organisation.TimeZone);
        Assert.Equal([DayOfWeek.Sunday, DayOfWeek.Monday], organisation.WorkWeek);
        Assert.Same(Language.ARABIC, organisation.DefaultLanguage);
        Assert.Equal(HasanaServer.START, organisation.SetUpAt);
        Person admin = await db.People.SingleAsync(Ct);
        Assert.Equal("huda@alnoor.example", admin.Email);
        Assert.DoesNotContain(PASSWORD, admin.PasswordHash);
    }

    [Fact]
    public async Task The_first_workspace_admin_keeps_the_language_they_set_up_in_not_the_workspace_default()
    {
        string database = await postgres.CreateDatabaseAsync();
        await using HasanaServer server = new(database);

        await server.Api<ISetupService>().SetUpAsync(Form(form => form.AdminLanguage = Language.ENGLISH), Ct);

        await using HasanaDbContext db = TestDatabase.Open(database);
        Assert.Same(Language.ARABIC, (await db.Organisations.SingleAsync(Ct)).DefaultLanguage);
        Assert.Same(Language.ENGLISH, (await db.People.SingleAsync(Ct)).Language);
    }

    [Fact]
    public async Task Setup_refuses_a_password_under_14_characters_and_creates_nobody()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<ISetupService>().SetUpAsync(Form(form => form.Password = "13 characters"), Ct));

        Assert.Equal(Refusal.ShortPassword, refusal.Reason);
        Assert.False((await server.Api<ISignInService>().GetStateAsync(Ct)).IsSetUp);
    }

    [Fact]
    public async Task Once_set_up_setup_is_refused()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        ISetupService setup = server.Api<ISetupService>();
        await setup.SetUpAsync(Form(), Ct);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => setup.SetUpAsync(Form(form => form.AdminEmail = "intruder@example.com"), Ct));

        Assert.Equal(Refusal.AlreadySetUp, refusal.Reason);
    }

    [Fact]
    public async Task Two_setups_at_once_create_one_workspace_admin()
    {
        string database = await postgres.CreateDatabaseAsync();
        await using HasanaServer server = new(database);
        ISetupService setup = server.Api<ISetupService>();

        Task[] setups = [setup.SetUpAsync(Form(), Ct), setup.SetUpAsync(Form(form => form.AdminEmail = "second@example.com"), Ct)];
        await Assert.ThrowsAsync<RefusedException>(() => Task.WhenAll(setups));

        Assert.Equal(1, setups.Count(task => task.IsCompletedSuccessfully));
        await using HasanaDbContext db = TestDatabase.Open(database);
        Assert.Equal(1, await db.People.CountAsync(Ct));
    }

    /// <summary>
    ///     A complete Setup page, as the first workspace admin of a Riyadh organisation fills it in, then changed by
    ///     <paramref name="change" />.
    /// </summary>
    internal static SetupForm Form(Action<SetupForm>? change = null)
    {
        SetupForm form = new()
        {
            OrganisationName = "Al-Noor Studio",
            TimeZone = "Asia/Riyadh",
            WorkWeek = [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday],
            DefaultLanguage = Language.ARABIC,
            AdminName = "Huda Al-Harbi",
            AdminEmail = ADMIN_EMAIL,
            Password = PASSWORD,
            AdminLanguage = Language.ARABIC,
        };
        change?.Invoke(form);
        return form;
    }
}
