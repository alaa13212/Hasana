using System.Net;
using System.Net.Http.Headers;
using Hasana.Demo.Site;
using Hasana.Demo.Stores;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>The demo site: the data it fills itself with, choosing whom to be, and backups.</summary>
[Collection<OrganisationTests>]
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
        await requests.AskAsync(new DemoAction(DemoActionKind.Backup, string.Empty), Ct);
        await install.RestartAsync();
        string backup = (await new DemoDatabases(install.Settings).ListAsync(DemoKeeper.BACKUP_PREFIX, Ct))[^1];
        List<string> before = await NamesAsync();
        await install.ReadAsync(db => db.Projects.ExecuteUpdateAsync(projects => projects.SetProperty(project => project.Name, "Broken"), Ct));

        await requests.AskAsync(new DemoAction(DemoActionKind.Restore, backup), Ct);
        await install.RestartAsync();

        Assert.Equal(before, await NamesAsync());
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

    private Task<List<string>> NamesAsync() => install.ReadAsync(db => db.Projects.OrderBy(project => project.Id).Select(project => project.Name).ToListAsync(Ct));

    /// <summary>What a page of the demo sends: the encoded fields <paramref name="Form" /> to <paramref name="Path" />.</summary>
    private readonly record struct Answer(string Path, string Form);
}
