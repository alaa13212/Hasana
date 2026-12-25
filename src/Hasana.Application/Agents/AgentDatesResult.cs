using System.Text.Json.Serialization;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>What an agent's Date change moved, of one task or of several, with the token that undoes it all.</summary>
public sealed record AgentDatesResult
{
    /// <summary>What undoes the change until <see cref="UndoExpiresAt" />; null when nothing moved.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing moved.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    /// <summary>The Due date of the one task before and after; null for several.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateMove? Due { get; init; }

    /// <summary>The Start date of the one task before and after; null for several.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateMove? Start { get; init; }

    /// <summary>Whether the one task is a Milestone; null for several.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsMilestone { get; init; }

    /// <summary>Whether a Due date moved later on a task that is no Milestone.</summary>
    public bool IsPushedLater { get; init; }

    /// <summary>Whether clearing the Due date stopped the one task's Repeat; null for several.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? DidStopRepeat { get; init; }

    /// <summary>How many of several tasks had another date before; null for one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MovedCount { get; init; }

    /// <summary>The dependent tasks the change shifted, in the order they moved.</summary>
    public IReadOnlyList<ShiftedTask> Shifted { get; init; } = [];

    /// <summary>The dependent tasks left in conflict, with why.</summary>
    public IReadOnlyList<KeptTask> Kept { get; init; } = [];

    /// <summary>The answer for one task.</summary>
    public static AgentDatesResult From(DateChangeResult result) => new()
    {
        UndoToken = result.UndoToken,
        UndoExpiresAt = result.UndoExpiresAt,
        Due = result.Due,
        Start = result.Start,
        IsMilestone = result.IsMilestone,
        IsPushedLater = result.IsPushedLater,
        DidStopRepeat = result.DidStopRepeat,
        Shifted = result.Shifted,
        Kept = result.Kept,
    };

    /// <summary>The answer for several tasks.</summary>
    public static AgentDatesResult From(SelectionDatesResult result) => new()
    {
        UndoToken = result.UndoToken,
        UndoExpiresAt = result.UndoExpiresAt,
        IsPushedLater = result.IsDueDateLater,
        MovedCount = result.MovedCount,
        Shifted = result.Shifted,
        Kept = result.Kept,
    };
}
