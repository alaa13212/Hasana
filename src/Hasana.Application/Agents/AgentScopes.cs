using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>The two OAuth scopes a connection can have, one for each access level.</summary>
public static class AgentScopes
{
    public const string READ = "read";
    public const string READ_WRITE = "read-write";

    public static IReadOnlyList<string> All { get; } = [READ, READ_WRITE];

    public static string Of(AgentAccess access) => access == AgentAccess.ReadAndChange ? READ_WRITE : READ;
}
