using System.Text.Json;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Reports;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.RemoteService;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Reading;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What is read before a person opens it, and that the page or pane then asks for none of it again.</summary>
public sealed class ReadingAheadTests : TaskCalendarContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static readonly string PANE = RemoteRoutes.RouteOf(nameof(ITaskPaneService), nameof(ITaskPaneService.GetPaneAsync));

    private static readonly PersonDetail PERSON = new(9, "Sara Nasser", false, [new PersonTeam(DefaultServerAnswers.ART, "Art")], [], []);

    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    private IReadingAhead Ahead => Services.GetRequiredService<IReadingAhead>();

    public ReadingAheadTests()
    {
        UseLanguage("en");
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddScoped<IRemoteServiceInvoker>(_ => new RecentAnswers(new JsonServer(Server), _clock));
        Server.Answer<IReportService, WorkReport>(service => service.GetTeamAsync(0, default!, default), DefaultServerAnswers.EMPTY_REPORT with { Dates = new ReportDates(new DateOnly(2026, 9, 9), new DateOnly(2026, 12, 8)) });
        Server.Answer<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default), PERSON);
    }

    [Theory]
    [InlineData("/my-tasks")]
    [InlineData("/projects")]
    [InlineData("/projects/1")]
    [InlineData("/projects/1?view=board")]
    [InlineData("/projects/1?view=board&group=done")]
    [InlineData("/projects/1?view=overview")]
    [InlineData("/projects/1?view=timeline")]
    [InlineData("/projects/1/settings")]
    [InlineData("/people/9")]
    [InlineData("/teams")]
    [InlineData("/teams/1")]
    [InlineData("/teams/1/report")]
    [InlineData("/portfolios")]
    [InlineData("/portfolios/51")]
    public void A_page_opened_soon_after_asks_for_nothing_that_was_read_ahead(string address)
    {
        Ahead.Begin(address, isPressed: false);
        string[] read = Server.Routes.Where(route => !route.StartsWith("SavedViewService/", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(read);
        Server.ClearCalls();

        Open(address);

        Assert.Empty(Server.Routes.Intersect(read));
    }

    [Theory]
    [InlineData("/projects/1/settings", 7)]
    [InlineData("/portfolios/51", 3)]
    public void A_press_also_reads_what_the_parts_of_the_page_ask(string address, int reads)
    {
        Ahead.Begin(address, isPressed: false);
        Ahead.Begin(address, isPressed: true);
        string[] read = [.. Server.Routes];
        Assert.Equal(reads, read.Distinct().Count());
        Server.ClearCalls();

        Open(address);

        Assert.Empty(Server.Routes.Intersect(read));
    }

    [Fact]
    public void An_address_that_narrows_its_page_or_that_nobody_reads_ahead_is_left_alone()
    {
        Ahead.Begin("/projects/1?filter=x", isPressed: true);
        Ahead.Begin("/inbox", isPressed: true);

        Assert.Empty(Server.Routes);
    }

    [Fact]
    public void Pointing_at_many_things_reads_two_at_a_time_and_a_press_always_reads()
    {
        Server.Hold<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default));

        Ahead.Begin("/projects/1/settings", isPressed: false);
        Ahead.Begin("/projects/1/settings", isPressed: true);
        Ahead.Begin("/projects/2/settings", isPressed: false);
        Ahead.Begin("/projects/3/settings", isPressed: false);
        Ahead.Begin("/projects/4/settings", isPressed: true);

        Assert.Equal([1L, 2L, 4L], Server.Sent<IProjectService, long>(service => service.GetProjectSettingsAsync(0, default)));
    }

    [Fact]
    public void A_task_pointed_at_on_a_page_is_read_as_it_opens_there()
    {
        Open("/projects/1");
        Server.ClearCalls();

        Ahead.Begin($"/projects/1?task={TASK}", isPressed: false);

        TaskPaneQuery query = Assert.Single(Server.Sent<ITaskPaneService, TaskPaneQuery>(service => service.GetPaneAsync(default!, default)));
        Assert.Equal((TASK, (long?)1), (query.TaskId, query.OpenedFromProjectId));
        Assert.Equal([PANE], Server.Routes);
    }

    [Fact]
    public async Task The_pages_everybody_uses_are_read_once_the_app_has_been_open_for_a_while()
    {
        Task reading = Ahead.BeginUsualAsync();
        Assert.Empty(Server.Routes);

        _clock.Advance(ReadingAhead.USUAL_AFTER);
        await reading;

        Assert.Single(Server.CallsTo<IMyWorkService>(service => service.GetMyTasksAsync(default!, default)));
        Assert.Single(Server.CallsTo<ITeamService>(service => service.GetTeamsAsync(default)));
        Assert.Single(Server.CallsTo<IProjectService>(service => service.GetProjectsAsync(default)));
    }

    [Fact]
    public void Nothing_is_read_ahead_without_a_connection()
    {
        Services.GetRequiredService<IConnection>().Lose();

        Ahead.Begin("/teams", isPressed: true);

        Assert.Empty(Server.Routes);
    }

    private void Open(string address)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        OpenableAddress opened = OpenableAddress.From(address);
        switch (opened.Root, opened.Id, opened.Rest)
        {
            case ("/my-tasks", _, _): ShowPage<MyTasksPage>(); break;
            case ("/projects", null, _): ShowPage<ProjectsPage>(); break;
            case ("/projects", { } id, null): ShowPage<ProjectPage>(page => page.Add(shown => shown.ProjectId, id)); break;
            case ("/projects", { } id, _): ShowPage<ProjectSettingsPage>(page => page.Add(shown => shown.ProjectId, id)); break;
            case ("/people", { } id, _): ShowPage<PersonPage>(page => page.Add(shown => shown.PersonId, id)); break;
            case ("/teams", null, _): ShowPage<TeamsPage>(); break;
            case ("/teams", { } id, null): ShowPage<TeamPage>(page => page.Add(shown => shown.TeamId, id)); break;
            case ("/teams", { } id, _): ShowPage<TeamReportPage>(page => page.Add(shown => shown.TeamId, id)); break;
            case ("/portfolios", null, _): ShowPage<PortfoliosPage>(); break;
            case ("/portfolios", { } id, _): ShowPage<PortfolioPage>(page => page.Add(shown => shown.PortfolioId, id)); break;
        }
    }

    /// <summary>Answers as <paramref name="server" /> does, with the text that Hasana would send it as.</summary>
    private sealed class JsonServer(IRemoteServiceInvoker server) : IRemoteServiceInvoker
    {
        public Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) => server.InvokeAsync<TResult>(route, arguments, cancellationToken);

        public async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
        {
            TResult result = await server.InvokeAsync<TResult>(route, arguments, cancellationToken);
            return new RemoteAnswer<TResult>(result, JsonSerializer.SerializeToUtf8Bytes(result, RemoteJson.OPTIONS));
        }

        public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) => server.InvokeAsync(route, arguments, cancellationToken);
    }
}
