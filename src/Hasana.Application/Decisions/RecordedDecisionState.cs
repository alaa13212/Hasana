namespace Hasana.Application.Decisions;

/// <summary>Whether a Recorded decision stands, a newer one supersedes it, or it was withdrawn.</summary>
public enum RecordedDecisionState
{
    Standing,

    Superseded,

    Withdrawn,
}
