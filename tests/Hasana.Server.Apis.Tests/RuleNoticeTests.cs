using Hasana.Application.Inbox;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Rules;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Inbox tells of a change and of what the Rules it set off did.</summary>
public sealed class RuleNoticeTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    private static RuleTriggerForm Landed => new() { Kind = RuleTriggerKind.LandedInIntake };

    [Fact]
    public async Task Whoever_set_the_rule_off_is_told_of_what_it_did_to_them()
    {
        await Rules.MakeAsync(("To Mona", RuleCast.Added), RuleCast.AssignTo(Cast.Mona));

        long task = await AddAsync("Sketch");

        InboxItemView told = Assert.Single(await Rules.InboxAsync(Cast.Mona, task)).Item;
        Assert.Equal((NoticeKind.Assigned, "To Mona", true), (told.Kind, told.Actor.Name, told.IsNew));
        Assert.Contains("The rule “\u2068To Mona\u2069”", told.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_task_that_lands_in_an_Intake_and_is_assigned_at_once_tells_only_the_assignee(bool isSeenBetween)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Rules.MakeAsync(("To Dina", Landed), RuleCast.AssignTo(Cast.Dina));
        await Cast.Mona.AssignTeamAsync(task, Cast.ArtId);
        if (isSeenBetween)
            await SeeAsync(Cast.Dina, task);

        await Rules.RunAsync();

        Assert.Empty(await Rules.InboxAsync(Cast.Sami, task));
        (InboxQueue queue, InboxItemView told) = Assert.Single(await Rules.InboxAsync(Cast.Dina, task));
        Assert.Equal((InboxQueue.AssignedToMe, NoticeKind.Assigned, true), (queue, told.Kind, told.IsNew));
    }

    [Fact]
    public async Task What_several_rules_of_one_change_tell_a_person_of_a_task_is_one_row_that_asks_most()
    {
        await Rules.MakeAsync(("Mention", RuleCast.Added), RuleCast.Say($"[@x](hasana:person/{Cast.Dina.Id})"));
        await Rules.MakeAsync(("Assign", RuleCast.Added), RuleCast.AssignTo(Cast.Dina), RuleCast.Say("Yours", RuleRoles.Assignee));

        long task = await AddAsync("Sketch");
        Assert.Equal(NoticeKind.Assigned, Assert.Single(await Rules.InboxAsync(Cast.Dina, task)).Item.Kind);

        long other = await AddAsync("Ink");
        Assert.Equal(NoticeKind.Assigned, Assert.Single(await Rules.InboxAsync(Cast.Dina, other)).Item.Kind);
    }

    [Fact]
    public async Task A_later_change_by_hand_is_a_row_of_its_own()
    {
        await Rules.MakeAsync(("Mention", RuleCast.Added), RuleCast.Say($"[@x](hasana:person/{Cast.Dina.Id})"));
        long task = await AddAsync("Sketch");

        await Cast.Mona.AssignAsync(task, Cast.Dina.Id);

        Assert.Equal([NoticeKind.Assigned, NoticeKind.MentionedYou], (await Rules.InboxAsync(Cast.Dina, task)).Select(row => row.Item.Kind).Order());
    }

    [Fact]
    public async Task An_arrival_held_while_it_can_be_undone_is_never_told_once_a_rule_assigned_the_task()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Rules.MakeAsync(("To Dina", Landed), RuleCast.AssignTo(Cast.Dina));
        AssignmentChangeResult sent = await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.ArtId, IsNoticeHeld = true }, Ct);
        await Rules.RunAsync();

        await Cast.Mona.Undo.CloseAsync(sent.UndoToken!.Value, Ct);

        Assert.Empty(await Rules.InboxAsync(Cast.Sami, task));
        Assert.Equal(NoticeKind.Assigned, Assert.Single(await Rules.InboxAsync(Cast.Dina, task)).Item.Kind);
    }

    [Fact]
    public async Task A_seen_row_changes_and_is_new_again_when_the_same_change_asks_more_of_the_person()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Rules.MakeAsync(("Welcome", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson }), RuleCast.Say("Hello", RuleRoles.Assignee));
        AssignmentChangeResult assigned = await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = Cast.Dina.Id, IsNoticeHeld = true }, Ct);
        await Rules.RunAsync();
        InboxItemView mentioned = Assert.Single(await Rules.InboxAsync(Cast.Dina, task)).Item;
        Assert.Equal((NoticeKind.MentionedYou, true), (mentioned.Kind, mentioned.IsNew));
        await SeeAsync(Cast.Dina, task);
        Assert.False(Assert.Single(await Rules.InboxAsync(Cast.Dina, task)).Item.IsNew);

        await Cast.Mona.Undo.CloseAsync(assigned.UndoToken!.Value, Ct);

        InboxItemView told = Assert.Single(await Rules.InboxAsync(Cast.Dina, task)).Item;
        Assert.Equal((mentioned.Id, NoticeKind.Assigned, "Mona Al-Saud", true), (told.Id, told.Kind, told.Actor.Name, told.IsNew));
    }

    private async Task SeeAsync(TestWorkspace.Member member, long taskId) =>
        await Cast.Workspace.Server.Api<IInboxService>(member.Browser).MarkItemsSeenAsync((await Rules.InboxAsync(member, taskId)).Select(row => row.Item.Id).ToArray(), Ct);
}
