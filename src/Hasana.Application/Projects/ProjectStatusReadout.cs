using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's Status updates say of it today: how it is going, null for no status, and whether a Status update is past its due day.</summary>
/// <param name="HasNoneSinceReopening">Whether the project is open though its latest Status update is a Complete one, which leaves it without a status until the next.</param>
public readonly record struct ProjectStatusReadout(StatusUpdateValue? Value, bool HasNoneSinceReopening = false, bool IsLate = false)
{
    /// <summary>The readout of a project whose latest Status update gives it <paramref name="value" />; null for one without any.</summary>
    public static ProjectStatusReadout Saying(StatusUpdateValue? value, bool isLate = false) => new(value, false, isLate);

    /// <summary>The readout of an open project whose latest Status update is a Complete one.</summary>
    public static ProjectStatusReadout SinceReopening(bool isLate) => new(null, true, isLate);

    /// <summary>What they say once a completed project is open again.</summary>
    public ProjectStatusReadout Reopened() => Value == StatusUpdateValue.Complete ? SinceReopening(IsLate) : this;
}
