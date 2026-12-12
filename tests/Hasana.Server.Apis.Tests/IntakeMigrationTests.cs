using Hasana.Application.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hasana.Server.Apis.Tests;

public sealed class IntakeMigrationTests(PostgresContainer postgres)
{
    private const string SCHEMA_BEFORE = "20261212113443_AddProjectPins";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_task_assigned_before_Intakes_existed_is_assigned_to_its_owning_team_and_others_to_none()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long assigned = await mona.QuickAddAsync(project, "Sketch the hero");
        long unassigned = await mona.QuickAddAsync(project, "Ink the hero");
        await mona.AssignAsync(assigned, mona.Id);

        await using (HasanaDbContext db = workspace.OpenDatabase())
        {
            IMigrator migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(SCHEMA_BEFORE, Ct);
            await migrator.MigrateAsync(cancellationToken: Ct);
        }

        TaskDetail old = await mona.Tasks.GetTaskAsync(assigned, Ct);
        Assert.Equal(("Art", "Mona Al-Saud", null), (old.AssigneeTeam!.Name, old.Assignee!.Name, old.Requester?.Name));
        Assert.Null((await mona.Tasks.GetTaskAsync(unassigned, Ct)).AssigneeTeam);
    }
}
