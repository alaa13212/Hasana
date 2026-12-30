using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Projects;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the tests of Rules that need fixing share, on the cast's project and a server that runs every background worker.</summary>
public abstract class RuleFixingTestsBase(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    private protected RuleForm FormOf((string Name, RuleTriggerForm Trigger) rule, params RuleActionForm[] actions) => new() { Holder = RuleHolder.OfProject(Cast.ProjectId), Name = rule.Name, Trigger = rule.Trigger, Actions = [.. actions] };

    /// <summary>A Rule that is about the subtasks of the task with <paramref name="taskId" />.</summary>
    private protected RuleForm About(long taskId)
    {
        RuleForm form = FormOf(("Related", RuleCast.Added), RuleCast.Set(WorkStatus.Done));
        form.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.RelatedTo, Operator = FilterOperator.Is, Values = [$"{taskId}"] }] };
        return form;
    }

    private protected Task<RulesAndFormsInUse> UsersOfAsync(TestWorkspace.Member member, RuleUseQuery query) => Cast.Workspace.Server.Api<IRuleUseService>(member.Browser).FindRulesAndFormsUsingAsync(query, Ct);

    /// <summary>The Rules told to use what <paramref name="query" /> asks about, and whether each stops.</summary>
    private protected async Task<IEnumerable<(long, bool)>> StoppingAsync(TestWorkspace.Member member, RuleUseQuery query) => (await UsersOfAsync(member, query)).Rules.Select(rule => (rule.Id, rule.HasToStop));

    private protected Task RemoveSectionAsync(long sectionId) => Cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = sectionId }, Ct);

    /// <summary>Has Mona remove the section and lets the time to undo that pass.</summary>
    private protected async Task RemoveSectionForGoodAsync(long sectionId)
    {
        await RemoveSectionAsync(sectionId);
        await ExpireAsync<RemovedSectionExpiry>();
    }

    private protected Task SeatAsync(TestWorkspace.Member member, long teamId) => SeatAsync(member, (teamId, TeamRole.Member));

    private protected Task SeatAsync(TestWorkspace.Member member, (long TeamId, TeamRole Role) seat) =>
        Cast.Workspace.Server.Api<ITeamService>(Cast.Workspace.Admin.Browser).SetMemberAsync(new MembershipForm { TeamId = seat.TeamId, PersonId = member.Id, Role = seat.Role }, Ct);

    private protected async Task<RuleView> ReadAsync(long ruleId) => (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == ruleId);

    /// <summary>How many notices of a Rule that skips an action, and of one that stopped, <paramref name="member" /> has once the Rules were looked over.</summary>
    private protected async Task<(int Skips, int Stopped)> ToldAsync(TestWorkspace.Member member)
    {
        await Rules.RunAsync();
        return (await Cast.Workspace.ToldAsync(member, NoticeKind.RuleSkipsAction), await Cast.Workspace.ToldAsync(member, NoticeKind.RuleStopped));
    }

    /// <summary>How many of the notices <see cref="ToldAsync" /> counts are new for <paramref name="member" />.</summary>
    private protected async Task<(int Skips, int Stopped)> NewsAsync(TestWorkspace.Member member)
    {
        await Rules.RunAsync();
        List<InboxItemView> news = (await Cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.IsNew).ToList();
        return (news.Count(item => item.Kind == NoticeKind.RuleSkipsAction), news.Count(item => item.Kind == NoticeKind.RuleStopped));
    }
}
