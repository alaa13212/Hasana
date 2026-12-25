using Hasana.Application.Inbox;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_mention_outlives_the_arrival_the_same_rule_takes_back_in_either_order(bool isMentionedFirst)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        RuleActionForm[] actions = [RuleCast.Say(Mention(Cast.Sami)), RuleCast.AssignTo(Cast.Dina)];
        await Rules.MakeAsync(("Triage", Landed), isMentionedFirst ? actions : [.. actions.Reverse()]);
        await Cast.Mona.AssignTeamAsync(task, Cast.ArtId);
        await SeeAsync(Cast.Sami, task);

        await Rules.RunAsync();

        (InboxQueue queue, InboxItemView told) = Assert.Single(await Rules.InboxAsync(Cast.Sami, task));
        Assert.Equal((InboxQueue.Activity, NoticeKind.MentionedYou, "Triage", true), (queue, told.Kind, told.Actor.Name, told.IsNew));
        await AssertNothingBehindAsync();
    }

    [Fact]
    public async Task A_mention_in_the_Inbox_comes_back_when_the_arrival_that_took_its_row_is_taken_back()
    {
        await Rules.MakeAsync(("Triage", RuleCast.Added), RuleCast.Say(Mention(Cast.Sami)), RuleCast.SendTo(Cast.ArtId), RuleCast.AssignTo(Cast.Dina));

        long task = await AddAsync("Sketch");

        InboxItemView told = Assert.Single(await Rules.InboxAsync(Cast.Sami, task)).Item;
        Assert.Equal((NoticeKind.MentionedYou, "Triage", true), (told.Kind, told.Actor.Name, told.IsNew));
        await AssertNothingBehindAsync();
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

    [Fact]
    public async Task No_time_passes_for_a_held_notice_while_the_rules_take_long()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Rules.MakeAsync(("Welcome", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson }), RuleCast.Say("Hello", RuleRoles.Assignee));
        await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = Cast.Dina.Id, IsNoticeHeld = true }, Ct);
        DateTimeOffset assignedAt = Cast.Workspace.Server.Clock.GetUtcNow();

        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {task} FOR UPDATE", () => Rules.RunAsync());

        Assert.Equal(assignedAt, Cast.Workspace.Server.Clock.GetUtcNow());
        Assert.Equal(NoticeKind.MentionedYou, Assert.Single(await Rules.InboxAsync(Cast.Dina, task)).Item.Kind);
    }

    [Fact]
    public async Task What_the_rules_of_a_project_did_is_one_group_named_by_the_project_and_apart_from_a_persons_own_changes()
    {
        await Rules.MakeAsync(("Sketches", RuleCast.Added), RuleCast.AssignTo(Cast.Dina));
        await AddAsync("Sketch");
        await AddAsync("Ink");
        long byHand = await Cast.Mona.QuickAddAsync(await Cast.Mona.CreateProjectAsync("Ideas", Cast.ArtId), "By hand");
        await Cast.Mona.AssignAsync(byHand, Cast.Dina.Id);

        IReadOnlyList<InboxItemView> items = await ItemsAsync(Cast.Dina, InboxQueue.AssignedToMe);

        Assert.Null(items.Single(item => item.TaskId == byHand).Group);
        Assert.Equal([("The rules of \u2068Spring release\u2069 assigned you 2 tasks", "Spring release")],
            items.Where(item => item.TaskId != byHand).Select(item => (item.Group!.Text, item.Group.Subject)).Distinct());
    }

    [Fact]
    public async Task A_group_names_the_project_of_its_rules_while_the_rule_of_one_of_its_items_is_known()
    {
        await Rules.MakeAsync(("Sketches", RuleCast.Added), RuleCast.AssignTo(Cast.Dina));
        await AddAsync("Sketch");
        long newest = await AddAsync("Ink");
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.InboxItems.Where(item => item.TaskId == newest).ExecuteUpdateAsync(set => set.SetProperty(item => item.RuleId, (long?)null), Ct);

        Assert.Equal(["The rules of \u2068Spring release\u2069 assigned you 2 tasks"], (await ItemsAsync(Cast.Dina, InboxQueue.AssignedToMe)).Select(item => item.Group!.Text).Distinct());
    }

    [Fact]
    public async Task Two_rules_of_a_project_the_reader_may_not_read_are_one_group_that_names_neither_it_nor_them()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Zeppelin", (Cast.ArtId, ItemVisibility.Private));
        long design = await Cast.Workspace.CreateTeamAsync("Design");
        TestWorkspace.Member lead = await Cast.Workspace.AddPersonToAsync("Nora Hadi", (design, TeamRole.Lead));
        foreach ((string name, RuleTriggerForm trigger) in new[] { ("On arrival", RuleCast.Added), ("Once started", RuleCast.Gets(WorkStatus.InProgress)) })
        {
            long rule = await Rules.MakeAsync(Cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(secret), Name = name, Trigger = trigger, Actions = [RuleCast.SendTo(design)] });
            long task = await Cast.Mona.QuickAddAsync(secret, name);
            await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
            await Rules.RunAsync();
            await Rules.Of(Cast.Mona).DeleteRuleAsync(rule, Ct);
        }

        IReadOnlyList<InboxItemView> items = await ItemsAsync(lead, InboxQueue.TeamIntake);
        Assert.Equal([("A rule sent 2 tasks to \u2068Design\u2069's Intake", null)], items.Select(item => (item.Group!.Text, item.Group.Subject)).Distinct());
        Assert.All(items, item => Assert.Null(item.TaskProject));
    }

    private static string Mention(TestWorkspace.Member member) => $"[@x](hasana:person/{member.Id})";

    /// <summary>Asserts that no notice is kept behind an Inbox item.</summary>
    private async Task AssertNothingBehindAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.False(await db.InboxItems.AnyAsync(item => item.InFrontId != null, Ct));
    }

    private Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, InboxQueue queue) =>
        Cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);

    private async Task SeeAsync(TestWorkspace.Member member, long taskId) =>
        await Cast.Workspace.Server.Api<IInboxService>(member.Browser).MarkItemsSeenAsync((await Rules.InboxAsync(member, taskId)).Select(row => row.Item.Id).ToArray(), Ct);
}
