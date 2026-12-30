using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Domain.Tasks;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A task waiting in an Intake as an agent reads it.</summary>
public sealed record AgentIntakeItem
{
    public required long TaskId { get; init; }

    public required string Name { get; init; }

    public required WorkStatus Status { get; init; }

    public required string? StatusName { get; init; }

    public required PersonSummary? Requester { get; init; }

    public required PersonSummary? SuggestedAssignee { get; init; }

    public required DateOnly? RequestedDate { get; init; }

    /// <summary>When it came to the Intake; null when that is not known.</summary>
    public required DateTimeOffset? WaitingSince { get; init; }

    /// <summary>How many whole hours it has waited in the Intake; null when that is not known.</summary>
    public required int? WaitingHours { get; init; }

    public required bool IsPastTriageTarget { get; init; }

    /// <summary>Whether it is an Outside request.</summary>
    public required bool IsOutside { get; init; }

    /// <summary>The note its last assignee returned it to the Intake with; null for one that was not returned.</summary>
    public required string? ReturnNote { get; init; }

    /// <summary>The item <paramref name="row" /> shows, as it has waited at <paramref name="now" />.</summary>
    public static AgentIntakeItem From(IntakeRow row, DateTimeOffset now) => new()
    {
        TaskId = row.Id,
        Name = row.Name,
        Status = row.Status,
        StatusName = row.StatusName,
        Requester = row.Requester,
        SuggestedAssignee = row.SuggestedAssignee,
        RequestedDate = row.RequestedDate,
        WaitingSince = row.EnteredAt,
        WaitingHours = row.EnteredAt is { } entered ? (int)(now - entered).TotalHours : null,
        IsPastTriageTarget = row.IsPastTriageTarget,
        IsOutside = row.IsOutside,
        ReturnNote = row.ReturnNote,
    };
}
