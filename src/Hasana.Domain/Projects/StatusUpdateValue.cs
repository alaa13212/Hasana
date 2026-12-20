namespace Hasana.Domain.Projects;

/// <summary>How a <see cref="StatusUpdate" /> says its project is going.</summary>
public enum StatusUpdateValue
{
    OnTrack,
    AtRisk,
    OffTrack,
    OnHold,
    Complete,
    Dropped,
}
