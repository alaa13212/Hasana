using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Drafts;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Drafts;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the combined read of an opened task holds.</summary>
public sealed class TaskPanePartsTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_part_is_what_its_own_call_answers()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        ArtCast cast = await ArtCast.StartAsync(workspace);
        TestWorkspace.Member mona = cast.Mona;
        long task = await mona.QuickAddAsync(await mona.CreateProjectAsync("Spring release", cast.ArtId), "Draw the hero");
        long subtask = await mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Ink the hero" }, Ct);
        long below = await mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtask, Name = "Mix the ink" }, Ct);
        await mona.AssignAsync(subtask, mona.Id);
        await mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = subtask, Name = "Hero" }, Ct);
        await workspace.Server.Api<ICommentService>(mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = subtask, Body = "Ready" }, Ct);

        TaskPaneReading pane = await workspace.Server.Api<ITaskPaneService>(mona.Browser).GetPaneAsync(new TaskPaneQuery { TaskId = subtask }, Ct);

        AssertSame(await mona.Tasks.GetTaskAsync(subtask, Ct), pane.Task);
        AssertSame(await mona.Tasks.GetTaskAsync(task, Ct), pane.Parent);
        AssertSame(await mona.Tasks.GetRowRightsAsync(new TaskRowRightsQuery { TaskIds = [below] }, Ct), pane.SubtaskRights);
        AssertSame(await mona.Tasks.GetAssignableAsync(subtask, Ct), pane.Assignable);
        AssertSame(await mona.Tasks.GetDestinationsAsync(subtask, Ct), pane.Destinations);
        AssertSame(await mona.Tasks.GetRecentAssigneesAsync(subtask, false, Ct), pane.RecentAssignees);
        AssertSame(await mona.Reviews.GetRequestOptionsAsync(subtask, Ct), pane.RequestOptions);
        AssertSame(await mona.Tags.GetTaskTagChoicesAsync(new TaskTagQuery { TaskId = subtask }, Ct), pane.TagChoices);
        AssertSame(await mona.Projects.GetActiveProjectsAsync(Ct), pane.Projects);
        AssertSame(await workspace.Server.Api<ITeamService>(mona.Browser).GetTeamsAsync(Ct), pane.Teams);
        AssertSame(await workspace.Server.Api<IRecordedDecisionService>(mona.Browser).GetForTaskAsync(subtask, Ct), pane.RecordedDecisions);
        AssertSame(await workspace.Server.Api<ICommentService>(mona.Browser).GetCommentsAsync(subtask, Ct), pane.Comments);
        AssertSame(await workspace.Server.Api<ITaskActivityService>(mona.Browser).GetLatestActivityAsync(subtask, Ct), pane.Activity);
        AssertSame(await workspace.Server.Api<IDraftService>(mona.Browser).GetDraftAsync(DraftPlace.OfComment(subtask), Ct), pane.Draft);
    }

    private static void AssertSame<T>(T expected, T? actual) => Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
}
