namespace Hasana.Domain.Agents;

/// <summary>What a connection lets an agent do with its person's rights.</summary>
public enum AgentAccess
{
    /// <summary>Read what the person may read, and change nothing.</summary>
    ReadOnly,

    /// <summary>Read, and make the changes the person may make.</summary>
    ReadAndChange,
}
