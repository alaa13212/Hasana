using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often a search looks through the texts of tasks, how it checks Custom fields, and how it counts what is expected.</summary>
public sealed class SearchQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    [Fact]
    public async Task A_search_looks_a_word_up_once_and_finds_its_tasks_once_without_listing_every_task_of_every_project()
    {
        long art = await Workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long task = await mona.QuickAddAsync(project, "Quillwort harvest");
        SearchResults found = SearchResults.Empty;

        await Queries.OfAsync(async () => found = await Workspace.Server.Api<ISearchService>(mona.Browser).SearchAsync(new SearchForm { Text = "quillwort", Kind = SearchKind.Task }, Ct));

        Assert.Equal((task, 1), (Assert.Single(found.Tasks.Items).Id, found.Tasks.Total));
        Assert.Equal(2, Queries.OfText("FROM task_field_values AS "));
        Assert.Equal(0, Queries.OfText("INNER JOIN task_ancestors AS "));
    }

    [Fact]
    public async Task More_found_tasks_with_something_expected_say_their_count_with_no_more_queries()
    {
        long art = await Workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        await mona.QuickAddAsync(project, "Quillwort harvest");
        await SearchAsync();
        (int ofOne, SearchResults one) = await SearchAsync();
        await AddExpectingAsync();
        await AddExpectingAsync();

        (int ofMore, SearchResults more) = await SearchAsync();

        Assert.Equal(ofOne, ofMore);
        Assert.Equal([new ExpectedProgress(0, 0)], one.Tasks.Items.Select(task => task.Row!.Expected));
        Assert.Equal([0, 1, 1], more.Tasks.Items.Select(task => task.Row!.Expected.Needed).Order());

        async Task AddExpectingAsync()
        {
            long task = await mona.QuickAddAsync(project, "Quillwort drying");
            await Workspace.Server.Api<IExpectedDeliverableService>(mona.Browser).SaveAsync(new ExpectedDeliverableForm { TaskId = task, Name = "Hero" }, Ct);
        }

        async Task<(int Count, SearchResults Found)> SearchAsync()
        {
            SearchResults found = SearchResults.Empty;
            int count = await Queries.OfAsync(async () => found = await Workspace.Server.Api<ISearchService>(mona.Browser).SearchAsync(new SearchForm { Text = "quillwort", Kind = SearchKind.Task }, Ct));
            return (count, found);
        }
    }
}
