using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's Status updates say of it today: how it is going, null for no status, and whether a Status update is past its due day.</summary>
/// <param name="Gap">What leaves it without a status though it has Status updates; null for a project with a status or without any update.</param>
public readonly record struct ProjectStatusReadout(StatusUpdateValue? Value, StatusGap? Gap = null, bool IsLate = false)
{
    /// <summary>The readout of a project whose latest Status update gives it <paramref name="value" />; null for one without any.</summary>
    public static ProjectStatusReadout Saying(StatusUpdateValue? value, bool isLate = false) => new(value, null, isLate);

    /// <summary>The readout of an open project whose latest Status update is a Complete one, which <paramref name="gap" /> leaves without a status.</summary>
    public static ProjectStatusReadout Without(StatusGap gap, bool isLate) => new(null, gap, isLate);

    /// <summary>What they say once a completed project is open again.</summary>
    public ProjectStatusReadout Reopened() => Value == StatusUpdateValue.Complete ? Without(StatusGap.SinceReopening, IsLate) : this;
}
