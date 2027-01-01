using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>The indexes that reads of a large workspace need, each used by the statements Hasana sends once PostgreSQL is told to avoid reading whole tables.</summary>
public sealed class IndexUseTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string NO_WHOLE_TABLES = "-c enable_seqscan=off";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private HasanaSession _server = null!;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead));
        _project = await lina.CreateProjectAsync("Spring release", art);
        _task = await lina.QuickAddAsync(_project, "Zigzag page");
        await FillAsync(_project);
        _server = _workspace.Server.On(new HasanaServer(new NpgsqlConnectionStringBuilder(_workspace.Server.Database) { Options = NO_WHOLE_TABLES, Pooling = false }.ConnectionString, HasanaServer.WebOnly));
        _server.ReadAll();
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        await _workspace.DisposeAsync();
    }

    [Theory]
    [InlineData("zigzag", "ix_tasks_name_search_text_words", "ix_tasks_name_search_text_parts")]
    [InlineData("zi", "ix_tasks_name_search_text_words")]
    public Task Suggesting_a_task_finds_its_name_by_index(string typed, params string[] indexes) =>
        AssertUsesAsync(indexes, async () =>
        {
            IReadOnlyList<SearchSuggestion> found = await Api<ISearchService>().SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Related, Text = typed }, Ct);
            Assert.Contains(_task, found.Select(task => task.Id));
        });

    [Fact]
    public Task The_deleted_list_finds_deleted_tasks_and_comments_by_index() =>
        AssertUsesAsync(["ix_tasks_deleted_at", "ix_comments_deleted_at"], () => Api<IDeletionService>().GetDeletedAsync(Ct));

    [Fact]
    public Task The_Decisions_of_a_task_find_the_tasks_merged_into_it_by_index() =>
        AssertUsesAsync(["ix_task_activities_target_id"], () => Api<IRecordedDecisionService>().GetForTaskAsync(_task, Ct));

    [Theory]
    [InlineData(FilterField.Section)]
    [InlineData(FilterField.Reviewer)]
    [InlineData(FilterField.DueDate)]
    public Task Counting_the_values_of_a_field_finds_the_tasks_of_the_project_by_index(FilterField field) =>
        AssertUsesAsync(["ix_task_homes_project_id_section_id_position"], () => Api<ITaskFilterService>().CountValuesAsync(new ValueCountForm { Page = new ProjectQuery { ProjectId = _project }, Field = new FilterCondition { Field = field } }, Ct));

    /// <summary>Adds 2,000 standing tasks to the project, and as many comments and history entries, then counts the rows for the planner.</summary>
    private async Task FillAsync(long project)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO tasks (project_id, name, description, description_version, status, position, created_at, push_count, shift_push_count, is_milestone, is_outside, is_with_reviewers, search_text, name_search_text)
             SELECT task.project_id, 'Budget ' || number, '', 0, task.status, number, task.created_at, 0, 0, false, false, false, 'budget ' || number, 'budget ' || number
             FROM tasks task CROSS JOIN generate_series(1, 2000) number WHERE task.project_id = {project};
             INSERT INTO comments (task_id, author_kind, body, created_at, search_text)
             SELECT id, 0, 'Done', created_at, 'done' FROM tasks WHERE project_id = {project};
             INSERT INTO task_activities (task_id, actor_kind, at, kind)
             SELECT id, 0, created_at, 'Created' FROM tasks WHERE project_id = {project};
             ANALYZE tasks, comments, task_activities;
             """, Ct);
    }

    private T Api<T>() where T : notnull => _server.Api<T>(_workspace.Admin.Browser);

    /// <summary>Fails unless <paramref name="read" /> makes PostgreSQL look in each of <paramref name="indexes" />.</summary>
    private async Task AssertUsesAsync(string[] indexes, Func<Task> read)
    {
        Dictionary<string, long> before = await ScansAsync(indexes);
        Assert.Equal(indexes.Order(), before.Keys.Order());

        await read();

        await CodeWaits.UntilAsync(async () =>
        {
            Dictionary<string, long> after = await ScansAsync(indexes);
            return indexes.All(index => after[index] > before[index]);
        });
    }

    /// <summary>How often PostgreSQL has looked in each of <paramref name="indexes" /> that exists.</summary>
    private async Task<Dictionary<string, long>> ScansAsync(string[] indexes)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Database.SqlQuery<IndexScans>($"SELECT indexrelname::text AS name, idx_scan AS count FROM pg_stat_user_indexes")
            .Where(index => indexes.Contains(index.Name)).ToDictionaryAsync(index => index.Name, index => index.Count, Ct);
    }

    private sealed record IndexScans(string Name, long Count);
}
