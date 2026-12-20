namespace Hasana.Domain.Projects;

/// <summary>How a project's tasks move when a task they wait on moves later.</summary>
public enum ShiftMode
{
    /// <summary>Its tasks keep their dates, conflict or not.</summary>
    None,

    /// <summary>Its tasks move by as many Working days as the task they wait on, keeping every gap.</summary>
    MaintainBuffer,

    /// <summary>Its tasks move only when they would overlap the task they wait on, and only as far as that needs.</summary>
    ConsumeBuffer,
}
