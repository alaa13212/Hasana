namespace Hasana.Application.Agents;

/// <summary>How the arguments of the tools that change one task or several describe the tasks.</summary>
public static class AgentTaskText
{
    /// <summary>What names one task.</summary>
    public const string ONE = "The one task to change. Exactly one of taskId and taskIds is required.";

    /// <summary>What names several tasks.</summary>
    public const string SEVERAL = "The tasks to change alike, at most 100, all or none. Exactly one of taskId and taskIds is required.";
}
