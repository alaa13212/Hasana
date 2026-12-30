using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whom a comment on a task, its completion and its going to someone tell of it.</summary>
public sealed class TaskNewsTests(PostgresContainer postgres) : InboxNewsTestsBase(postgres)
{
    [Fact]
    public async Task A_comment_tells_the_assignee_the_Requester_and_the_Followers_but_its_author_and_those_told_as_mentioned()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await Cast.Workspace.Server.Api<IFollowerService>(Cast.Sara.Browser).FollowTaskAsync(Asked, Ct);

        await CommentAsync(Cast.Mona, $"Darker, {Mention(Cast.Sara)}?");

        Assert.Equal(["Mona Al-Saud commented on Sketch the hero"], await WordsAsync(Cast.Huda, NoticeKind.TaskCommented));
        Assert.Equal([NoticeKind.MentionedYou], await KindsAsync(Cast.Sara));
        Assert.DoesNotContain(NoticeKind.TaskCommented, await KindsAsync(Cast.Mona));

        await CommentAsync(Cast.Huda, "Yes, darker.");

        Assert.Single(await WordsAsync(Cast.Mona, NoticeKind.TaskCommented));
        Assert.Equal([NoticeKind.MentionedYou, NoticeKind.TaskCommented], (await KindsAsync(Cast.Sara)).Order());
    }

    [Fact]
    public async Task Comments_on_one_task_join_into_one_item_that_the_latest_makes_new_again()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await CommentAsync(Cast.Mona, "First.");
        await CommentAsync(Cast.Lina, "Second.");

        InboxItemView joined = Assert.Single(await ItemsAsync(Cast.Huda), item => item.Kind == NoticeKind.TaskCommented);
        Assert.Equal("Lina Haddad", joined.Actor.Name);

        await InboxOf(Cast.Huda).MarkSeenAsync(joined.Id, Ct);
        await CommentAsync(Cast.Mona, "Third.");

        Assert.True(Assert.Single(await ItemsAsync(Cast.Huda), item => item.Kind == NoticeKind.TaskCommented).IsNew);
    }

    [Fact]
    public async Task Deleting_the_latest_comment_brings_back_the_newest_one_left_unread_and_restoring_it_the_latest()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await CommentAsync(Cast.Sara, "Read long ago.");
        await InboxOf(Cast.Huda).MarkSeenAsync(Assert.Single(await ItemsAsync(Cast.Huda), item => item.Kind == NoticeKind.TaskCommented).Id, Ct);
        long check = await CommentAsync(Cast.Mona, "Please check.");
        long oops = await CommentAsync(Cast.Lina, "Oops.");
        ICommentService lina = Cast.Workspace.Server.Api<ICommentService>(Cast.Lina.Browser);

        await lina.DeleteCommentAsync(oops, Ct);
        Assert.Equal(["Mona Al-Saud commented on Sketch the hero"], await WordsAsync(Cast.Huda, NoticeKind.TaskCommented));
        Assert.True(Assert.Single(await ItemsAsync(Cast.Huda), item => item.Kind == NoticeKind.TaskCommented).IsNew);

        await lina.RestoreCommentAsync(oops, Ct);
        Assert.Equal(["Lina Haddad commented on Sketch the hero"], await WordsAsync(Cast.Huda, NoticeKind.TaskCommented));

        await lina.DeleteCommentAsync(oops, Ct);
        await Cast.Workspace.Server.Api<ICommentService>(Cast.Mona.Browser).DeleteCommentAsync(check, Ct);
        Assert.Empty(await WordsAsync(Cast.Huda, NoticeKind.TaskCommented));
    }

    [Fact]
    public async Task Completing_a_task_tells_its_Requester_under_Waiting_on_others_unless_they_did_it()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);

        await StatusAsync(Cast.Mona, WorkStatus.Done);

        Assert.Equal(["Mona Al-Saud completed Sketch the hero, which you asked for"], await WordsAsync(Cast.Huda, NoticeKind.TaskCompleted));
        Assert.Contains(await InboxOf(Cast.Huda).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct), item => item.Kind == NoticeKind.TaskCompleted);
        Assert.DoesNotContain(NoticeKind.TaskCompleted, await KindsAsync(Cast.Mona));

        await StatusAsync(Cast.Huda, WorkStatus.InProgress);
        await StatusAsync(Cast.Huda, WorkStatus.Done);
        Assert.Single(await WordsAsync(Cast.Huda, NoticeKind.TaskCompleted));
    }

    [Theory]
    [InlineData(HeldEnd.Closed, 1)]
    [InlineData(HeldEnd.Expired, 1)]
    [InlineData(HeldEnd.Undone, 0)]
    public async Task A_completion_that_can_be_undone_is_told_when_its_offer_ends(HeldEnd end, int told)
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);

        StatusChangeResult completed = await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Asked, Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);
        Assert.Empty(await WordsAsync(Cast.Huda, NoticeKind.TaskCompleted));
        await Cast.Workspace.EndOfferAsync(Cast.Mona, (completed.UndoToken!.Value, end));

        Assert.Equal(told, (await WordsAsync(Cast.Huda, NoticeKind.TaskCompleted)).Count);
    }

    [Fact]
    public async Task Completing_a_Milestone_tells_its_Requester_nothing()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await Cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = Asked, IsMilestone = true }, Ct);

        await StatusAsync(Cast.Mona, WorkStatus.Done);

        Assert.DoesNotContain(NoticeKind.TaskCompleted, await KindsAsync(Cast.Huda));
    }

    [Fact]
    public async Task Taking_a_task_from_its_assignee_tells_them_in_Activity_who_has_it_now()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);

        await Cast.Lina.AssignAsync(Asked, Cast.Sara.Id);
        Assert.Equal(["Lina Haddad gave your task Sketch the hero to Sara Nasser"], await WordsAsync(Cast.Mona, NoticeKind.TaskGivenAway));
        Assert.Contains(await InboxOf(Cast.Mona).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.TaskGivenAway);

        await Cast.Lina.AssignAsync(Asked, Cast.Lina.Id);
        Assert.Equal(["Lina Haddad took over your task Sketch the hero"], await WordsAsync(Cast.Sara, NoticeKind.TaskGivenAway));

        await Cast.Lina.AssignAsync(Asked, Cast.Mona.Id);
        Assert.Empty(await WordsAsync(Cast.Lina, NoticeKind.TaskGivenAway));
    }

    [Fact]
    public async Task Sending_an_assigned_task_to_a_team_tells_its_assignee_which()
    {
        long studio = await Cast.Workspace.CreateTeamAsync("Studio");
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);

        await Cast.Lina.AssignTeamAsync(Asked, studio);

        Assert.Equal(["Lina Haddad sent your task Sketch the hero to Studio"], await WordsAsync(Cast.Mona, NoticeKind.TaskGivenAway));
    }

    [Theory]
    [InlineData(HeldEnd.Closed, 1)]
    [InlineData(HeldEnd.Expired, 1)]
    [InlineData(HeldEnd.Undone, 0)]
    public async Task A_reassignment_that_can_be_undone_is_told_when_its_offer_ends(HeldEnd end, int told)
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);

        AssignmentChangeResult given = await Cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = Asked, PersonId = Cast.Sara.Id, IsNoticeHeld = true }, Ct);
        Assert.Empty(await WordsAsync(Cast.Mona, NoticeKind.TaskGivenAway));
        await Cast.Workspace.EndOfferAsync(Cast.Lina, (given.UndoToken!.Value, end));

        Assert.Equal(told, (await WordsAsync(Cast.Mona, NoticeKind.TaskGivenAway)).Count);
    }

    [Fact]
    public async Task An_assignee_who_got_the_task_back_before_the_offer_ended_is_not_told_it_went()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await Cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = Asked, PersonId = Cast.Sara.Id, IsNoticeHeld = true }, Ct);
        await Cast.Lina.AssignAsync(Asked, Cast.Mona.Id);

        await Cast.Workspace.ExpireDateChangesAsync();

        Assert.Empty(await WordsAsync(Cast.Mona, NoticeKind.TaskGivenAway));
    }

    [Fact]
    public async Task The_first_person_a_request_goes_to_is_told_to_its_Requester_once_with_the_Due_date()
    {
        await Cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = Asked, PersonId = Cast.Mona.Id, DueDate = Day(17) }, Ct);

        InboxItemView told = Assert.Single(await InboxOf(Cast.Huda).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct), item => item.Kind == NoticeKind.RequestAssigned);
        Assert.Equal(Day(17), told.Standing.DueDate);
        Assert.Equal(["Lina Haddad gave Art's task Sketch the hero to Mona Al-Saud"], await WordsAsync(Cast.Huda, NoticeKind.RequestAssigned));

        await Cast.Lina.AssignAsync(Asked, Cast.Sara.Id);
        await Cast.Lina.AssignTeamAsync(Asked, Cast.ArtId);
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        Assert.Single(await WordsAsync(Cast.Huda, NoticeKind.RequestAssigned));
    }

    [Fact]
    public async Task A_request_its_Requester_had_first_is_not_told_as_assigned_when_it_goes_to_somebody_else_later()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Huda.Id);
        await Cast.Huda.ReturnAsync(Asked, "Too busy");

        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);

        Assert.Empty(await WordsAsync(Cast.Huda, NoticeKind.RequestAssigned));
    }

    [Fact]
    public async Task A_request_its_Requester_first_gave_away_is_not_told_as_assigned_after_a_return()
    {
        long asked = await Cast.Lina.QuickAddAsync(Cast.ProjectId, "Ink the hero");
        await Cast.Lina.AssignTeamAsync(asked, Cast.ArtId);
        TestWorkspace.Member dina = await Cast.Workspace.AddPersonToAsync("Dina Saleh", (Cast.ArtId, TeamRole.Dispatcher));
        await Cast.Lina.AcceptAsync(asked, Cast.Mona.Id);
        await Cast.Mona.ReturnAsync(asked, "Too busy");

        await dina.AcceptAsync(asked, Cast.Sara.Id);

        Assert.DoesNotContain(NoticeKind.RequestAssigned, (await ItemsAsync(Cast.Lina, asked)).Select(item => item.Kind));
    }

    [Fact]
    public async Task A_request_someone_claims_is_told_as_taken_on()
    {
        await Cast.Workspace.AllowClaimingAsync(Cast.ArtId);
        await Cast.Workspace.Server.Api<IIntakeService>(Cast.Mona.Browser).ClaimAsync(Asked, Ct);

        Assert.Equal(["Mona Al-Saud took on Art's task Sketch the hero"], await WordsAsync(Cast.Huda, NoticeKind.RequestAssigned));
    }

    [Fact]
    public async Task A_request_given_to_its_own_Requester_tells_them_only_that_it_is_theirs()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Huda.Id);

        Assert.Equal([NoticeKind.Assigned], await KindsAsync(Cast.Huda));
    }

    [Fact]
    public async Task A_rejection_that_also_moves_the_Due_date_leads_and_the_date_stands_behind_it()
    {
        await Cast.Huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = Asked, Date = Day(10) }, Ct);
        await Cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = Asked, PersonId = Cast.Mona.Id, DueDate = Day(10) }, Ct);
        await Cast.Mona.RequestApprovalAsync(Asked, Cast.Sara);
        HashSet<long> before = (await ItemsAsync(Cast.Huda)).Select(item => item.Id).ToHashSet();
        GoTo(13);

        await VerdictAsync(Cast.Sara, (Verdict.Reject, "Not this hero"));

        Assert.True((await Cast.Mona.Tasks.GetTaskAsync(Asked, Ct)).DueDate > Day(10));
        Assert.Equal([NoticeKind.WorkRejected], (await ItemsAsync(Cast.Huda)).Where(item => !before.Contains(item.Id)).Select(item => item.Kind));
    }

    [Fact]
    public async Task An_assignee_a_verdict_s_comment_mentions_gets_only_the_mention()
    {
        await Cast.Lina.AcceptAsync(Asked, Cast.Mona.Id);
        await Cast.Mona.RequestApprovalAsync(Asked, Cast.Sara);

        await VerdictAsync(Cast.Sara, (Verdict.RequestChanges, $"Darker, {Mention(Cast.Mona)}"));

        Assert.Equal([NoticeKind.Assigned, NoticeKind.MentionedYou], (await KindsAsync(Cast.Mona)).Order());
    }

    private static string Mention(TestWorkspace.Member member) => $"[@x](hasana:person/{member.Id})";
}
