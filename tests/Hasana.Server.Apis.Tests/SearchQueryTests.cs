using Hasana.Application.Search;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often a search looks through the texts of tasks and how it checks Custom fields.</summary>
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
}
