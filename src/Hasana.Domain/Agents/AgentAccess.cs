namespace Hasana.Domain.Agents;

/// <summary>What a connection lets an agent do with its person's rights; each level allows all that the one before it does.</summary>
public enum AgentAccess
{
    /// <summary>Read what the person may read, and change nothing.</summary>
    ReadOnly,

    /// <summary>Read, and make the changes the person may make.</summary>
    ReadAndChange,

    /// <summary>Read, change, and answer the reviews and Decision requests that wait for the person.</summary>
    ReadChangeAndReview,
}
