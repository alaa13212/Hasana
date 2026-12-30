namespace Hasana.Application.Projects;

/// <summary>What leaves an open project whose latest Status update is a Complete one without a status until the next.</summary>
public enum StatusGap
{
    /// <summary>It was completed and reopened.</summary>
    SinceReopening,

    /// <summary>It is open though nobody reopened it, such as an imported one.</summary>
    NotCurrent,
}
