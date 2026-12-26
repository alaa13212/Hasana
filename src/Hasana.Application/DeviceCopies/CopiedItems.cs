using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.DeviceCopies;

/// <summary>Tasks and projects a device keeps copies of, by their ids, and the teams whose member loads it does.</summary>
public sealed class CopiedItems
{
    /// <summary>The most tasks, the most projects and the most teams asked about at once.</summary>
    public const int MAX_COUNT = 5000;

    [MaxCount(Refusal.TooManyCopiedItems, MAX_COUNT)]
    public List<long> TaskIds { get; set; } = [];

    [MaxCount(Refusal.TooManyCopiedItems, MAX_COUNT)]
    public List<long> ProjectIds { get; set; } = [];

    /// <summary>The teams whose members' loads were copied with their Intake, which only those who triage it see.</summary>
    [MaxCount(Refusal.TooManyCopiedItems, MAX_COUNT)]
    public List<long> TriagedTeamIds { get; set; } = [];
}
