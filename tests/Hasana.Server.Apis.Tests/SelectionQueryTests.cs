using Hasana.Application.Selections;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the standing of a Selection asks of the database.</summary>
public sealed class SelectionQueryTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Many_tasks_read_as_often_as_one()
    {
        QueryCount queries = new();
        await using TestWorkspace workspace = await queries.StartWorkspaceAsync(postgres);
        long art = await workspace.CreateTeamAsync("Print");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long[] taskIds = [await mona.QuickAddAsync(project, "Sketch"), await mona.QuickAddAsync(project, "Ink"), await mona.QuickAddAsync(project, "Paint")];
        ISelectionService selections = workspace.Server.Api<ISelectionService>(mona.Browser);
        await selections.GetStandingAsync(taskIds, Ct);

        int one = await queries.OfAsync(() => selections.GetStandingAsync([taskIds[0]], Ct));
        int many = await queries.OfAsync(() => selections.GetStandingAsync(taskIds, Ct));

        Assert.True(one > 0);
        Assert.Equal(one, many);
    }
}
