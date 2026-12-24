using Hasana.Domain.People;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.People;

/// <summary>An Actor that is no person, with rights of its own.</summary>
/// <param name="Standing">What it may do in the workspace, as a person of the same standing may.</param>
internal sealed record SystemActor(ActorKind Kind, WorkspaceStanding Standing)
{
    /// <summary>GitHub, which has no rights in any team.</summary>
    public static readonly SystemActor GITHUB = new(ActorKind.GitHub, new WorkspaceStanding(false, new Dictionary<long, TeamRole>()));
}
