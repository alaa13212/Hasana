using System.Text;
using Hasana.Application.Attachments;
using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>What an import makes of subtasks that moved in Asana between two fetches of the crawl, whose lists then disagree on where they belong.</summary>
public sealed class AsanaMovedSubtaskImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    /// <summary>How long a load may take before its test fails and breaks it off.</summary>
    private const int HANG_LIMIT_MILLISECONDS = 60_000;

    [Fact(Timeout = HANG_LIMIT_MILLISECONDS)]
    public async Task Subtasks_that_contain_each_other_are_each_made_once()
    {
        Crawl.Fill("1001", $"[{Record("2100")}]");
        Nest("2100", "2101");
        Nest("2101", "2102");
        Nest("2102", "2101", "2100", "2102", "2103");

        await Crawl.LoadProjectsAsync();

        Assert.Equal([("2100", null), ("2101", "2100"), ("2102", "2101"), ("2103", "2102")], await TreeAsync());
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(6, await db.TaskAncestors.CountAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(SPRING)]
    [InlineData(OLD)]
    public async Task A_subtask_that_two_tasks_list_is_made_once_with_its_own_subtasks_also_across_projects(string first)
    {
        if (first == OLD)
            Crawl.Fill("1002", $"[{Record("2100")}]");

        Crawl.Fill("1001", first == OLD ? $"[{Record("2200")}]" : $"[{Record("2100")},{Record("2200")}]");
        Nest("2100", "2300");
        Nest("2200", "2300", "2201");
        Nest("2300", "2301");

        await Crawl.LoadProjectsAsync();

        Assert.Equal([("2100", null), ("2200", null), ("2201", "2200"), ("2300", "2100"), ("2301", "2300")], await TreeAsync());
    }

    [Fact]
    public async Task A_subtask_that_two_tasks_of_one_tree_list_is_made_once()
    {
        Crawl.Fill("1001", $"[{Record("2100")}]");
        Nest("2100", "2101", "2102");
        Nest("2101", "2300");
        Nest("2102", "2300");

        await Crawl.LoadProjectsAsync();

        Assert.Equal([("2100", null), ("2101", "2100"), ("2102", "2100"), ("2300", "2101")], await TreeAsync());
    }

    [Fact]
    public async Task A_subtask_that_its_project_lists_too_keeps_its_own_subtasks_in_both_places()
    {
        Crawl.Fill("1001", $"[{Record("2100")},{Record("2101")}]");
        Nest("2100", "2101");
        Nest("2101", "2102");

        await Crawl.LoadProjectsAsync();

        Assert.Equal([("2100", null), ("2101", null), ("2101", "2100"), ("2102", "2101"), ("2102", "2101")], await TreeAsync());
    }

    [Fact]
    public async Task A_subtask_is_not_lost_to_a_task_that_another_project_made_without_it()
    {
        Crawl.Fill("1002", $"[{Record("2200")}]");
        Crawl.Fill("1001", $"[{Record("2200")},{Record("2100")}]");
        Nest("2200", "2300");
        Nest("2100", "2300");
        await Crawl.CrawlAsync();
        await EmptyAsync("1002", "2200");

        await Crawl.LoadCrawledProjectsAsync();

        Assert.Equal([("2100", null), ("2200", null), ("2300", "2100")], await TreeAsync());
    }

    private static string Record(string gid) => $$"""{"gid":"{{gid}}","name":"Task {{gid}}","num_subtasks":1}""";

    private void Nest(string parent, params string[] subtasks) => Crawl.Asana.Changed[$"tasks/{parent}/subtasks"] = $$"""{"data":[{{string.Join(',', subtasks.Select(Record))}}]}""";

    /// <summary>Has what the crawl of the project <paramref name="project" /> stored list no subtasks of <paramref name="parent" />.</summary>
    private async Task EmptyAsync(string project, string parent)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        string key = await db.RawItems.Where(item => item.Project!.Gid == project && item.Kind == RawItemKind.Subtasks && item.Gid == parent).Select(item => item.StorageKey).SingleAsync(Ct);
        IAttachmentStorage storage = Workspace.Server.Services.GetRequiredService<IAttachmentStorage>();
        await storage.DeleteAsync(key, Ct);
        using MemoryStream content = new(Encoding.UTF8.GetBytes("[]"));
        await storage.SaveAsync(key, content, Ct);
    }

    /// <summary>The Asana id of every task and of its parent, null for a listed one, in order.</summary>
    private async Task<List<(string Gid, string? Parent)>> TreeAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        List<TaskItem> tasks = await db.Tasks.AsNoTracking().Include(task => task.Parent).ToListAsync(Ct);
        return tasks.Select(task => (task.AsanaGid!, task.Parent?.AsanaGid)).Order().ToList();
    }
}
