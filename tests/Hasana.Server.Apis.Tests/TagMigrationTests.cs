using Hasana.Application.Activity;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hasana.Server.Apis.Tests;

public sealed class TagMigrationTests(PostgresContainer postgres)
{
    private const string SCHEMA_BEFORE = "20261212151445_MoveCustomFieldsToProjects";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_tag_on_every_task_is_kept_and_listed_by_the_projects_of_the_task()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long spring = await mona.CreateProjectAsync("Spring release", art);
        long ideas = await mona.CreateProjectAsync("Ideas", art);
        long quiet = await mona.CreateProjectAsync("Quiet", (art, ProjectVisibility.Private));
        long both = await mona.QuickAddAsync(spring, "Sketch the hero");
        await mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = both, ProjectId = ideas }, Ct);
        long top = await mona.QuickAddAsync(spring, "Rig the hero");
        long child = await mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = top, Name = "Skeleton" }, Ct);
        long grandchild = await mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Hands" }, Ct);

        await using (HasanaDbContext db = workspace.OpenDatabase())
        {
            IMigrator migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(SCHEMA_BEFORE, Ct);
            await db.Database.ExecuteSqlAsync(
                $"""
                 INSERT INTO tags (id, name) VALUES (1001, 'Urgent'), (1002, 'urgent'), (1003, 'Theme'), (1004, 'Deep'), (1005, 'Unused');
                 INSERT INTO task_tags (task_id, tag_id) VALUES ({both}, 1001), ({both}, 1002), ({both}, 1003), ({top}, 1002), ({grandchild}, 1004);
                 INSERT INTO task_activities (task_id, actor_id, at, kind, "from", "to") VALUES ({top}, {mona.Id}, now(), 'TagAdded', NULL, 'urgent');
                 """, Ct);
            await migrator.MigrateAsync(cancellationToken: Ct);
        }

        ProjectTagView[] inSpring = (await mona.Tags.GetProjectTagsAsync(spring, Ct)).ToArray();
        Assert.Equal([("Deep", (TagColour)(1004 % 8)), ("Theme", (TagColour)(1003 % 8)), ("Urgent", (TagColour)(1001 % 8))], inSpring.Select(tag => (tag.Name, tag.Colour)));
        Assert.Equal(["Theme", "Urgent"], (await mona.Tags.GetProjectTagsAsync(ideas, Ct)).Select(tag => tag.Name));
        Assert.Empty(await mona.Tags.GetProjectTagsAsync(quiet, Ct));
        Assert.Equal(["Theme", "Urgent"], await TagNamesAsync(mona, both));
        Assert.Equal(["Urgent"], await TagNamesAsync(mona, top));
        Assert.Equal(["Deep"], await TagNamesAsync(mona, grandchild));
        IReadOnlyList<ActivityView> history = await workspace.Server.Api<ITaskActivityService>(mona.Browser).GetActivityAsync(top, Ct);
        Assert.Contains(history, entry => entry is { Kind: ActivityKind.TagAdded, To: "urgent" });
    }

    [Fact]
    public async Task A_workspace_without_projects_keeps_its_tags_listed_nowhere()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);

        await using HasanaDbContext db = workspace.OpenDatabase();
        IMigrator migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(SCHEMA_BEFORE, Ct);
        await db.Database.ExecuteSqlAsync($"INSERT INTO tags (id, name) VALUES (1001, 'Urgent'), (1002, 'URGENT')", Ct);
        await migrator.MigrateAsync(cancellationToken: Ct);

        Assert.Equal(["Urgent"], await db.Tags.Select(tag => tag.Name).ToListAsync(Ct));
        Assert.Empty(await db.ProjectTags.ToListAsync(Ct));
    }

    private static async Task<IEnumerable<string>> TagNamesAsync(TestWorkspace.Member member, long taskId) =>
        (await member.Tasks.GetTaskAsync(taskId, Ct)).Tags.Select(tag => tag.Name);
}
