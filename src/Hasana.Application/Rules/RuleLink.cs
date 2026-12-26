using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>Where the pages of Rules live, by what the Rules belong to.</summary>
public static class RuleLink
{
    /// <summary>The path of the page that lists the Rules of <paramref name="holder" />.</summary>
    public static string ListPathOf(RuleHolder holder) => holder switch
    {
        { TeamId: { } teamId } => $"{IntakeLink.PathOf(teamId)}/{ProjectLink.RULES_SEGMENT}",
        { IsPerson: true } => MyTasksLink.RULES_PATH,
        _ => ProjectLink.RulesPathOf(holder.ProjectId!.Value),
    };

    /// <summary>The path of the page that makes a new Rule of <paramref name="holder" />.</summary>
    public static string NewPathOf(RuleHolder holder) => $"{ListPathOf(holder)}/{ProjectLink.NEW_SEGMENT}";

    /// <summary>The path of the page of a Rule of <paramref name="holder" />.</summary>
    public static string PathOf(RuleHolder holder, long ruleId) => $"{ListPathOf(holder)}/{ruleId}";

    /// <summary>The path of the page of a Rule of <paramref name="holder" /> showing what it did.</summary>
    public static string RunsPathOf(RuleHolder holder, long ruleId) => $"{PathOf(holder, ruleId)}?{ProjectLink.TAB_QUERY}={ProjectLink.RUNS_TAB}";
}
