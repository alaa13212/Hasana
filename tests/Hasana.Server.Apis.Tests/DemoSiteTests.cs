using System.Net;
using System.Net.Http.Headers;
using Hasana.Demo;
using Hasana.Demo.Site;
using Hasana.Demo.Stores;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>The demo site: the data it fills itself with, choosing whom to be, and backups.</summary>
public sealed class DemoSiteTests(DemoInstall install) : IClassFixture<DemoInstall>
{
    private const string PAGE = "text/html";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_data_that_comes_with_the_demo_has_something_to_show_everywhere()
    {
        Assert.Equal("Al Noor", await install.ReadAsync(db => db.Organisations.Select(organisation => organisation.Name).SingleAsync(Ct)));
        Assert.Equal(6, await install.ReadAsync(db => db.People.CountAsync(Ct)));
        Assert.True(await install.ReadAsync(db => db.Tasks.AnyAsync(task => task.ClosedAt != null, Ct)));
        Assert.True(await install.ReadAsync(db => db.Tasks.AnyAsync(task => task.ClosedAt == null, Ct)));
        Assert.True(await install.ReadAsync(db => db.Portfolios.AnyAsync(Ct)));
        Assert.True(await install.ReadAsync(db => db.Goals.AnyAsync(Ct)));
        Assert.True(await install.ReadAsync(db => db.Forms.AnyAsync(Ct)));
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        Assert.False(await install.ReadAsync(db => db.Tasks.AnyAsync(task => task.CreatedAt > now, Ct)));
    }

    [Fact]
    public async Task A_visitor_gives_the_code_and_then_becomes_whom_they_choose()
    {
        await using HasanaServer server = StartServer();
        using HttpClient browser = NewBrowser(server);
        long lina = await install.ReadAsync(db => db.People.Where(person => person.Name == "Lina Farouk").Select(person => person.Id).SingleAsync(Ct));

        Assert.Contains("access code", await browser.GetStringAsync("/projects", Ct));
        Assert.DoesNotContain("Lina Farouk", await PostAsync(browser, new Answer(DemoSite.SIGN_IN_PATH, $"person={lina}")));
        Assert.Contains("did not work", await PostAsync(browser, new Answer(DemoSite.CODE_PATH, "code=wrong")));
        Assert.Contains("Lina Farouk", await PostAsync(browser, new Answer(DemoSite.CODE_PATH, $"code={DemoInstall.ACCESS_CODE}")));

        Assert.Contains(DemoSite.SCRIPT_PATH, await PostAsync(browser, new Answer(DemoSite.SIGN_IN_PATH, $"person={lina}&to=/projects")));
    }

    [Fact]
    public async Task A_wrong_code_in_the_link_says_so_and_the_right_one_opens_the_site()
    {
        await using HasanaServer server = StartServer();
        using HttpClient browser = NewBrowser(server);

        Assert.DoesNotContain("did not work", await browser.GetStringAsync(DemoSite.PATH, Ct));
        string refused = await browser.GetStringAsync($"{DemoSite.PATH}?code=wrong&to=/projects", Ct);
        Assert.Contains("did not work", refused);
        Assert.Contains("value=\"/projects\"", refused);
        Assert.Contains("Lina Farouk", await browser.GetStringAsync($"{DemoSite.PATH}?code={WebUtility.UrlEncode(DemoInstall.ACCESS_CODE)}", Ct));
    }

    [Fact]
    public async Task The_code_does_not_open_backups_and_resets()
    {
        await using HasanaServer server = StartServer();
        using HttpClient browser = NewBrowser(server);
        await PostAsync(browser, new Answer(DemoSite.CODE_PATH, $"code={DemoInstall.ACCESS_CODE}"));

        Assert.Contains("manage code", await browser.GetStringAsync(DemoSite.MANAGE_PATH, Ct));
        Assert.Contains("manage code", await PostAsync(browser, new Answer(DemoSite.ACTION_PATH, $"kind={nameof(DemoActionKind.Reset)}")));
        Assert.False(await new DemoRequests(install.Settings).HasAnyAsync(Ct));
    }

    [Fact]
    public async Task A_visitor_is_never_sent_to_another_site()
    {
        await using HasanaServer server = StartServer();
        using HttpClient browser = NewBrowser(server);

        string page = await browser.GetStringAsync($"{DemoSite.PATH}?to={WebUtility.UrlEncode("//evil.example")}", Ct);

        Assert.DoesNotContain("evil.example", page);
    }

    [Fact(DisableParallelization = true)]
    public async Task Restoring_a_backup_brings_back_what_was_there()
    {
        DemoRequests requests = new(install.Settings);
        string backup = await BackUpAsync();
        List<string> before = await NamesAsync();
        await install.ReadAsync(db => db.Projects.ExecuteUpdateAsync(projects => projects.SetProperty(project => project.Name, "Broken"), Ct));

        await requests.AskAsync(new DemoAction(DemoActionKind.Restore, backup), Ct);
        await install.RestartAsync();

        Assert.Equal(before, await NamesAsync());
    }

    [Fact(DisableParallelization = true)]
    public async Task Reset_and_restore_ask_first_and_a_backup_does_not()
    {
        DemoRequests requests = new(install.Settings);
        string backup = await BackUpAsync();
        await using HasanaServer server = StartServer();
        using HttpClient browser = NewBrowser(server);
        await PostAsync(browser, new Answer(DemoSite.MANAGE_CODE_PATH, "code=manage"));

        Assert.Contains("Reset the demo?", await PostAsync(browser, new Answer(DemoSite.ACTION_PATH, "kind=Reset")));
        string question = await PostAsync(browser, new Answer(DemoSite.ACTION_PATH, $"kind=Restore&name={backup}"));
        Assert.Contains("Restore the backup", question);
        Assert.Contains(DemoKeeper.MadeAt(backup), question);
        Assert.Contains("That backup is no longer kept", await PostAsync(browser, new Answer(DemoSite.ACTION_PATH, "kind=Restore&name=gone&sure=1")));
        Assert.False(await requests.HasAnyAsync(Ct));

        Assert.Contains("Reset started", await PostAsync(browser, new Answer(DemoSite.ACTION_PATH, "kind=Reset&sure=1")));
        Assert.Equal(new DemoAction(DemoActionKind.Reset, string.Empty), await requests.TakeAsync(Ct));
        Assert.Contains("Restore started", await PostAsync(browser, new Answer(DemoSite.ACTION_PATH, $"kind=Restore&name={backup}&sure=1")));
        Assert.Equal(new DemoAction(DemoActionKind.Restore, backup), await requests.TakeAsync(Ct));
        Assert.Contains("Backup started", await PostAsync(browser, new Answer(DemoSite.ACTION_PATH, "kind=Backup")));
        Assert.Equal(new DemoAction(DemoActionKind.Backup, string.Empty), await requests.TakeAsync(Ct));
    }

    [Fact]
    public void Backups_of_one_minute_can_be_told_apart() => Assert.Equal("2026-01-31 12:00:07", DemoKeeper.MadeAt("backup_20260131_120007"));

    [Theory]
    [InlineData("bakcup")]
    [InlineData("1")]
    [InlineData("backup", "now")]
    [InlineData("restore")]
    [InlineData("restore", "backup_20000101_000000")]
    public async Task A_command_that_cannot_be_done_ends_with_an_error(params string[] args)
    {
        await using StringWriter output = new();

        Assert.Equal(ExitCodes.FAILURE, await new DemoCommand(install.Settings, output).RunAsync(args));

        Assert.NotEmpty(output.ToString());
        Assert.False(await new DemoRequests(install.Settings).HasAnyAsync(Ct));
    }

    [Theory]
    [InlineData]
    [InlineData("--urls", "http://localhost:5000")]
    [InlineData("/urls=http://localhost:5000")]
    [InlineData("urls=http://localhost:5000")]
    [InlineData(MigrateCommand.NAME)]
    [InlineData(AdminLinkCommand.NAME, "lina@example.com")]
    public async Task What_is_meant_for_the_server_passes_through(params string[] args)
    {
        await using StringWriter output = new();

        Assert.Null(await new DemoCommand(install.Settings, output).RunAsync(args));

        Assert.Empty(output.ToString());
    }

    [Fact(DisableParallelization = true)]
    public async Task The_command_line_asks_for_a_backup_and_its_restore()
    {
        DemoRequests requests = new(install.Settings);
        string backup = await BackUpAsync();
        DemoCommand command = new(install.Settings, TextWriter.Null);

        Assert.Equal(ExitCodes.SUCCESS, await command.RunAsync(["Backup"]));
        Assert.Equal(new DemoAction(DemoActionKind.Backup, string.Empty), await requests.TakeAsync(Ct));
        Assert.Equal(ExitCodes.SUCCESS, await command.RunAsync(["restore", backup]));
        Assert.Equal(new DemoAction(DemoActionKind.Restore, backup), await requests.TakeAsync(Ct));
    }

    private static async Task<string> PostAsync(HttpClient browser, Answer answer)
    {
        using StringContent form = new(answer.Form, MediaTypeHeaderValue.Parse("application/x-www-form-urlencoded"));
        using HttpResponseMessage page = await browser.PostAsync(answer.Path, form, Ct);
        return await page.Content.ReadAsStringAsync(Ct);
    }

    private static HttpClient NewBrowser(HasanaServer server)
    {
        HttpClient browser = server.CreateClient();
        browser.DefaultRequestHeaders.Accept.ParseAdd(PAGE);
        return browser;
    }

    private HasanaServer StartServer() => new(install.Settings.ConnectionString, builder =>
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new DemoSite(install.Settings)));
    });

    /// <summary>Backs up the site and gives the name of the backup.</summary>
    private async Task<string> BackUpAsync()
    {
        await new DemoRequests(install.Settings).AskAsync(new DemoAction(DemoActionKind.Backup, string.Empty), Ct);
        await install.RestartAsync();
        return (await new DemoDatabases(install.Settings).ListAsync(DemoKeeper.BACKUP_PREFIX, Ct))[^1];
    }

    private Task<List<string>> NamesAsync() => install.ReadAsync(db => db.Projects.OrderBy(project => project.Id).Select(project => project.Name).ToListAsync(Ct));

    /// <summary>What a page of the demo sends: the encoded fields <paramref name="Form" /> to <paramref name="Path" />.</summary>
    private readonly record struct Answer(string Path, string Form);
}
