using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Reading;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>A project asks for its tasks while its default view is still being read, and uses that answer only when it is still what it asks for.</summary>
public sealed class AskedAlongsideDefaultTests : LocalisedContextBase
{
    private readonly TaskCompletionSource<PageDefault> _default;

    public AskedAlongsideDefaultTests()
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddScoped(_ => new EarlyAnswers(Server, TimeProvider.System));
        Services.AddScoped<IRemoteServiceInvoker>(provider => new CopiedReads(provider.GetRequiredService<EarlyAnswers>(), provider.GetRequiredService<IConnection>(),
            provider.GetRequiredService<IDeviceCopies>(), TimeProvider.System));
        _default = Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?task=1")]
    public void The_tasks_are_asked_for_once_and_before_the_default_arrives(string query)
    {
        IRenderedComponent<ProjectPage> page = ShowAt(query);
        Assert.Single(ProjectLoads());

        AnswerDefault(null);

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("[id^=task-name-]")));
        Assert.Single(ProjectLoads());
    }

    [Fact]
    public void A_default_that_filters_has_the_tasks_asked_for_anew()
    {
        IRenderedComponent<ProjectPage> page = Show();
        string? late = FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late));

        AnswerDefault(new SavedViewSettings { Where = ReadyFilters.Of(ReadyFilter.Late) });

        page.WaitForAssertion(() => Assert.Equal([null, late], ProjectLoads().Select(query => FilterAddress.Write(query.Where))));
    }

    [Theory]
    [InlineData("?view=board")]
    [InlineData("?sort=DueDate")]
    public void An_address_no_default_shows_over_has_its_tasks_asked_for_once_and_ahead(string query)
    {
        IRenderedComponent<ProjectPage> page = ShowAt(query);
        Assert.Single(ProjectLoads());

        AnswerDefault(new SavedViewSettings { Where = ReadyFilters.Of(ReadyFilter.Late) });

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("h1")));
        Assert.Null(Assert.Single(ProjectLoads()).Where);
    }

    [Fact]
    public void An_address_that_names_a_saved_view_has_nothing_asked_for_ahead()
    {
        ShowAt("?named=7");

        Assert.Empty(ProjectLoads());
    }

    private IRenderedComponent<ProjectPage> ShowAt(string query)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH) + query);
        return Show();
    }

    private IRenderedComponent<ProjectPage> Show() => Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private void AnswerDefault(SavedViewSettings? settings) =>
        _default.SetResult(new PageDefault(settings is null ? null : new SavedViewSummary(1, "Default", true, settings), true));
}
