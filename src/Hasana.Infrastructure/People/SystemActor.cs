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

    /// <summary>The Rule it is; null for another kind.</summary>
    public RuleMark? Rule { get; private init; }

    /// <summary>The Rule <paramref name="rule" />, read with its project, with the rights of a plain member of the project's team, set off by <paramref name="cause" />.</summary>
    public static SystemActor OfRule(Rule rule, RuleCause cause) =>
        new(ActorKind.Rule, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [rule.Project.TeamId] = TeamRole.Member })) { Rule = new RuleMark(rule.Id, cause) };
}
