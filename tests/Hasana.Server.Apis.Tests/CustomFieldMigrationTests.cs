using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hasana.Server.Apis.Tests;

public sealed class CustomFieldMigrationTests(PostgresContainer postgres)
{
    private const string SCHEMA_BEFORE = "20261212134740_AddWorkReviews";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_value_set_before_fields_belonged_to_projects_is_kept_in_a_copy_in_each_project_of_its_task()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long spring = await mona.CreateProjectAsync("Spring release", art);
        long ideas = await mona.CreateProjectAsync("Ideas", art);
        long quiet = await mona.CreateProjectAsync("Quiet", (art, ProjectVisibility.Private));
        long both = await mona.QuickAddAsync(spring, "Sketch the hero");
        await mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = both, ProjectId = ideas }, Ct);
        long idea = await mona.QuickAddAsync(ideas, "Name the villain");
        long top = await mona.QuickAddAsync(spring, "Rig the hero");
        long child = await mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = top, Name = "Skeleton" }, Ct);
        long grandchild = await mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Hands" }, Ct);

        await using (HasanaDbContext db = workspace.OpenDatabase())
        {
            IMigrator migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(SCHEMA_BEFORE, Ct);
            await db.Database.ExecuteSqlAsync(
                $"""
                 INSERT INTO custom_fields (id, name, kind) VALUES (1001, 'Size', 2), (1002, 'Notes', 0), (1003, 'Points', 1), (1004, 'size', 0), (1005, 'Unused', 2);
                 INSERT INTO custom_field_options (id, custom_field_id, name, position) VALUES (2001, 1001, 'Small', 1), (2002, 1001, 'Large', 2), (2003, 1005, 'Never picked', 1);
                 INSERT INTO task_field_values (task_id, custom_field_id, option_id) VALUES ({both}, 1001, 2002), ({idea}, 1001, 2001);
                 INSERT INTO task_field_values (task_id, custom_field_id, text) VALUES ({both}, 1002, 'In both'), ({top}, 1004, 'lower case');
                 INSERT INTO task_field_values (task_id, custom_field_id, number) VALUES ({grandchild}, 1003, 5);
                 """, Ct);
            await migrator.MigrateAsync(cancellationToken: Ct);
        }

        CustomFieldSummary[] inSpring = (await mona.Fields.GetProjectFieldsAsync(spring, Ct)).ToArray();
        CustomFieldSummary[] inIdeas = (await mona.Fields.GetProjectFieldsAsync(ideas, Ct)).ToArray();
        CustomFieldSummary unused = Assert.Single(await mona.Fields.GetProjectFieldsAsync(quiet, Ct));

        Assert.Equal([("Size", true), ("Notes", true), ("Points", true), ("size (2)", true), ("Unused", false)], inSpring.Select(field => (field.Name, field.IsListed)));
        Assert.Equal([("Size", true), ("Notes", true), ("Unused", false)], inIdeas.Select(field => (field.Name, field.IsListed)));
        Assert.Equal(("Unused", false), (unused.Name, unused.IsListed));
        Assert.Equal("Never picked", Assert.Single(unused.Options).Name);
        Assert.Equal(["Small", "Large"], inSpring[0].Options.Select(option => option.Name));
        Assert.Equal(["Small", "Large"], inIdeas[0].Options.Select(option => option.Name));

        TaskFieldView[] shared = (await mona.Tasks.GetTaskAsync(both, Ct)).Fields.ToArray();
        Assert.Equal(
            [("Ideas", "Size", "Large", null), ("Ideas", "Notes", null, "In both"), ("Spring release", "Size", "Large", null), ("Spring release", "Notes", null, "In both"),
                ("Spring release", "Points", null, null), ("Spring release", "size (2)", null, null)],
            shared.Select(field => (field.ProjectName!, field.Name, field.Options.SingleOrDefault(option => option.Id == field.OptionId)?.Name, field.Text)));
        TaskFieldView chosen = (await mona.Tasks.GetTaskAsync(idea, Ct)).Fields.First();
        Assert.Equal("Small", chosen.Options.Single(option => option.Id == chosen.OptionId).Name);
        Assert.Equal(5m, (await mona.Tasks.GetTaskAsync(grandchild, Ct)).Fields.Single(field => field.Name == "Points").Number);
        Assert.Equal("lower case", (await mona.Tasks.GetTaskAsync(top, Ct)).Fields.Single(field => field.Name == "size (2)").Text);
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateFieldName,
            () => mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = spring, Name = "SIZE" }, Ct));
    }
}
