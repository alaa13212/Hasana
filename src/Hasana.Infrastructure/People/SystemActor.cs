using Hasana.Application.Rules;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.People;

/// <summary>An Actor that is no person, with rights of its own.</summary>
/// <param name="Standing">What it may do in the workspace, as a person of the same standing may.</param>
internal sealed record SystemActor(ActorKind Kind, WorkspaceStanding Standing)
{
    /// <summary>GitHub, which has no rights in any team.</summary>
    public static readonly SystemActor GITHUB = new(ActorKind.GitHub, new WorkspaceStanding(false, new Dictionary<long, TeamRole>()));

    /// <summary>Someone without an account, who has no rights in any team.</summary>
    public static readonly SystemActor OUTSIDE = new(ActorKind.Outside, new WorkspaceStanding(false, new Dictionary<long, TeamRole>()));

    /// <summary>Hasana itself, for a job nobody is behind, which has no rights in any team.</summary>
    public static readonly SystemActor HASANA = new(ActorKind.Hasana, new WorkspaceStanding(false, new Dictionary<long, TeamRole>()));

    /// <summary>The Rule it is; null for another kind.</summary>
    public RuleMark? Rule { get; private init; }

    /// <summary>
    ///     The Rule <paramref name="rule" />, read with its project, running after <paramref name="cause" />, with the rights of a plain member of the project's team or, for a Rule of an
    ///     Intake, of a Dispatcher of the Intake's team.
    /// </summary>
    public static SystemActor OfRule(Rule rule, RuleCause cause) =>
        new(ActorKind.Rule, StandingOfRule(rule.Holder, rule.OwningTeamId))
        {
            Rule = new RuleMark(rule.Id, cause),
        };

    /// <summary>What a Rule of <paramref name="holder" />, a project or an Intake, may do in the workspace, the team with <paramref name="owningTeamId" /> looking after it.</summary>
    public static WorkspaceStanding StandingOfRule(RuleHolder holder, long owningTeamId) => new(false, new Dictionary<long, TeamRole> { [owningTeamId] = holder.IsIntake ? TeamRole.Dispatcher : TeamRole.Member });

    /// <summary>The same Rule with the task with <paramref name="taskId" /> in its hands.</summary>
    public SystemActor Holding(long taskId) => this with { Rule = Rule! with { HeldTaskId = taskId } };
}
