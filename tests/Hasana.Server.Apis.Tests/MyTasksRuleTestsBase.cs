using Hasana.Application.MyWork;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the tests of the Rules on a person's My Tasks share: Mona's, on a server that runs every background worker.</summary>
public abstract class MyTasksRuleTestsBase(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    /// <summary>Started by any task or answer newly on the person's My Tasks.</summary>
    private protected static RuleTriggerForm NewlyMine => new() { Kind = RuleTriggerKind.NewlyMine };

    private protected static RuleActionForm ToRecent => new() { Kind = RuleActionKind.MoveToRecent };

    private protected static RuleActionForm To(long sectionId) => new() { Kind = RuleActionKind.MoveToMySection, SectionId = sectionId };

    /// <summary>A Rule to make on the My Tasks of its owner.</summary>
    private protected static RuleForm FormOf((TestWorkspace.Member Owner, string Name, RuleTriggerForm Trigger) rule, params RuleActionForm[] actions) =>
        new() { Holder = RuleHolder.OfPerson(rule.Owner.Id), Name = rule.Name, Trigger = rule.Trigger, Actions = [.. actions] };

    private protected IMyWorkService Work(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IMyWorkService>(member.Browser);

    private protected Task<long> AddSectionAsync(TestWorkspace.Member member, string name) => Work(member).AddSectionAsync(new NewMyTaskSectionForm { Name = name }, Ct);

    /// <summary>Has the owner make a Rule on their My Tasks.</summary>
    private protected Task<long> MakeAsync((TestWorkspace.Member Owner, string Name, RuleTriggerForm Trigger) rule, params RuleActionForm[] actions) => Rules.MakeAsync(rule.Owner, FormOf(rule, actions));

    /// <summary>The Rules of the member as they read them.</summary>
    private protected async Task<IReadOnlyList<RuleView>> MineAsync(TestWorkspace.Member member) => (await Rules.Of(member).GetMyRulesAsync(Ct)).Rules;

    /// <summary>Where the task is on the member's My Tasks once the Rules ran: the name of the section, empty for Recently assigned; null when it is not there.</summary>
    private protected async Task<string?> PlaceAsync(TestWorkspace.Member member, long taskId)
    {
        await Rules.RunAsync();
        return (await Work(member).GetMyTasksAsync(new MyTasksQuery(), Ct)).Groups
            .Where(group => group.YourMove.Concat(group.WaitingOnOthers).Concat(group.CompletedThisWeek).Any(row => row.Task.Id == taskId)).Select(group => group.Name ?? string.Empty).SingleOrDefault();
    }

    /// <summary>The ids of the tasks that are the member's move in the section called <paramref name="name" />, in order.</summary>
    private protected async Task<long[]> YourMoveAsync(TestWorkspace.Member member, string name) =>
        (await Work(member).GetMyTasksAsync(new MyTasksQuery(), Ct)).Groups.Single(group => group.Name == name).YourMove.Select(row => row.Task.Id).ToArray();

    private protected override Task<ArtTeamCast> StartAsync(PostgresContainer container) => ArtTeamCast.StartWithWorkersAsync(container);

    private protected Task SetAsync(TestWorkspace.Member member, (long TaskId, WorkStatus Status) change) =>
        member.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = change.TaskId, Status = change.Status }, Ct);
}
