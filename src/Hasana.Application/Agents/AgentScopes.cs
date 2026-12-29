using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>The OAuth scopes a connection can have, one for each access level.</summary>
public static class AgentScopes
{
    public const string READ = "read";
    public const string READ_WRITE = "read-write";
    public const string READ_WRITE_REVIEW = "read-write-review";

    public static IReadOnlyList<string> All { get; } = [READ, READ_WRITE, READ_WRITE_REVIEW];

    public static string Of(AgentAccess access) => access switch
    {
        AgentAccess.ReadOnly => READ,
        AgentAccess.ReadAndChange => READ_WRITE,
        AgentAccess.ReadChangeAndReview => READ_WRITE_REVIEW,
        _ => throw new ArgumentOutOfRangeException(nameof(access)),
    };
}
