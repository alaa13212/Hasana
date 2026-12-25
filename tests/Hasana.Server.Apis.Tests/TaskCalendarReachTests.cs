using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>What reaches a team's calendar and the assignee's My Tasks without a change of the task they show.</summary>
public sealed class TaskCalendarReachTests(PostgresContainer postgres) : ArtTeamCalendarTestsBase(postgres)
{
    [Fact]
    public async Task A_project_made_private_or_public_or_given_other_members_reaches_the_calendars_of_its_tasks()
    {
        await AddOwnAsync();

        await AssertReachesAsync(() => SetVisibilityAsync(ItemVisibility.Private));
        await AssertReachesAsync(() => Cast.Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = Cast.ProjectId, PersonId = Cast.Omar.Id }, Ct));
        await AssertReachesAsync(() => Cast.Mona.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = Cast.ProjectId, PersonId = Cast.Omar.Id }, Ct));
        await AssertReachesAsync(() => SetVisibilityAsync(ItemVisibility.Public));
    }

    [Fact]
    public async Task A_project_with_another_name_reaches_the_calendars_of_its_tasks()
    {
        await AddOwnAsync();

        await AssertReachesAsync(async () =>
        {
            await using AsyncServiceScope scope = Cast.Workspace.Server.Services.CreateAsyncScope();
            HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
            Project project = await db.Projects.SingleAsync(item => item.Id == Cast.ProjectId, Ct);
            project.Name = "Summer release";
            await db.SaveChangesAsync(Ct);
        });
    }

    [Fact]
    public async Task A_deleted_or_restored_project_reaches_the_calendars_of_the_tasks_another_project_keeps()
    {
        long task = await AddOwnAsync();
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = await Cast.Mona.CreateProjectAsync("Autumn release", Cast.ArtId) }, Ct);
        TestWorkspace.Member admin = await Cast.Workspace.AddAdminAsync("Amal Admin");

        await AssertReachesAsync(() => Deletion(Cast.Sami).DeleteProjectAsync(Cast.ProjectId, Ct));
        await AssertReachesAsync(() => Deletion(admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = Cast.ProjectId }, Ct));
    }

    [Fact]
    public async Task A_renamed_task_reaches_the_calendars_of_its_subtasks()
    {
        long parent = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Walk cycle");
        long subtask = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Keys" }, Ct);
        await Cast.Mona.AssignAsync(subtask, Cast.Mona.Id);

        await AssertReachesAsync(() => Cast.Mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = parent, Name = "Run cycle" }, Ct));
    }

    /// <summary>Makes <paramref name="change" /> and checks that it reaches the calendar of the team above Mona's and her own My Tasks.</summary>
    private async Task AssertReachesAsync(Func<Task> change)
    {
        ChangeSignal onTeam = new();
        ChangeSignal onMine = new();
        await using IAsyncDisposable teamWatch = await Cast.Workspace.Server.ChangeFeed(Cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.TeamCalendar, Cast.StudioId), onTeam.SignalAsync);
        await using IAsyncDisposable mineWatch = await Cast.Workspace.Server.ChangeFeed(Cast.Mona.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, Cast.Mona.Id), onMine.SignalAsync);
        await onMine.DrainAsync();

        await onTeam.HearAsync(change);
        await onMine.WaitAsync();
    }

    private Task<long> AddOwnAsync() => Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");

    private Task SetVisibilityAsync(ItemVisibility visibility) => Cast.Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = Cast.ProjectId, Visibility = visibility }, Ct);

    private IDeletionService Deletion(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IDeletionService>(member.Browser);
}
