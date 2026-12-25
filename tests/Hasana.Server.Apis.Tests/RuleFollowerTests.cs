using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whom a Rule makes follow a task.</summary>
public sealed class RuleFollowerTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Fact]
    public async Task Chosen_people_the_assignee_and_the_Requester_follow_and_are_not_told()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.AssignTeamAsync(task, Cast.ArtId);
        await Cast.Sami.AssignAsync(task, Cast.Dina.Id);
        int before = (await Rules.InboxAsync(Cast.Dina, task)).Count;
        await Rules.MakeAsync(("Follow", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Follow(RuleRoles.Assignee | RuleRoles.Requester, Cast.Omar, Cast.Lina));

        await SetOffAsync(task);

        Assert.Superset(new HashSet<long> { Cast.Dina.Id, Cast.Mona.Id, Cast.Omar.Id, Cast.Lina.Id }, await FollowersAsync(task));
        Assert.Empty(await Rules.InboxAsync(Cast.Omar, task));
        Assert.Empty(await Rules.InboxAsync(Cast.Lina, task));
        Assert.Equal(before, (await Rules.InboxAsync(Cast.Dina, task)).Count);
    }

    [Fact]
    public async Task Someone_who_stopped_following_is_never_added_until_they_follow_again()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Omar.Followers.FollowTaskAsync(task, Ct);
        await Cast.Omar.Followers.UnfollowTaskAsync(task, Ct);
        long both = await Rules.MakeAsync(("Follow", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Follow(RuleRoles.None, Cast.Omar), RuleCast.Follow(RuleRoles.None, Cast.Omar, Cast.Lina));

        await SetOffAsync(task);

        Assert.Equal([Refusal.RuleNobodyToFollow, null], await Rules.SkippedAsync(both));
        IReadOnlySet<long> followers = await FollowersAsync(task);
        Assert.Equal((false, true), (followers.Contains(Cast.Omar.Id), followers.Contains(Cast.Lina.Id)));

        await Cast.Omar.Followers.FollowTaskAsync(task, Ct);
        Assert.Contains(Cast.Omar.Id, await FollowersAsync(task));
    }

    [Fact]
    public async Task A_deactivated_person_skips_the_action_and_cannot_be_chosen_anew()
    {
        long rule = await Rules.MakeAsync(("Follow", RuleCast.Added), RuleCast.Follow(RuleRoles.None, Cast.Omar, Cast.Lina));
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Omar.Id, Ct);

        long task = await AddAsync("Sketch");

        Assert.Equal([Refusal.UnknownPerson], await Rules.SkippedAsync(rule));
        Assert.DoesNotContain(Cast.Lina.Id, await FollowersAsync(task));
        RuleView saved = Assert.Single((await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules);
        RuleForm renamed = RuleForm.From(saved, RuleHolder.OfProject(Cast.ProjectId));
        renamed.Name = "Renamed";
        Assert.Equal(rule, await Rules.MakeAsync(Cast.Mona, renamed));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => Rules.MakeAsync(("New", RuleCast.Added), RuleCast.Follow(RuleRoles.None, Cast.Omar)));
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => Rules.MakeAsync(("New", RuleCast.Added), RuleCast.Follow(RuleRoles.SetOffBy)));
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => Rules.MakeAsync(("New", RuleCast.Added), RuleCast.Follow(RuleRoles.None)));
    }

    private async Task<HashSet<long>> FollowersAsync(long taskId) => (await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Followers.Select(follower => follower.Id).ToHashSet();

    private async Task SetOffAsync(long taskId)
    {
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.InProgress }, Ct);
        await Rules.RunAsync();
    }
}
