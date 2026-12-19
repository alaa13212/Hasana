namespace Hasana.Domain.Tasks;

/// <summary>When the blocked task may move relative to its blocking task.</summary>
public enum DependencyType
{
    /// <summary>The blocked task waits for the blocking task to finish.</summary>
    FinishToStart,

    /// <summary>The blocked task waits for the blocking task to start.</summary>
    StartToStart,

    /// <summary>The blocked task waits for the blocking task to finish before it finishes.</summary>
    FinishToFinish,

    /// <summary>The blocked task waits for the blocking task to start before it finishes.</summary>
    StartToFinish,
}
