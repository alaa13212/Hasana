using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as a list shows it: its name, status, how many subtasks it has, who it is assigned to, if anyone, whether it has a review, whether it awaits reassignment, its dates, and how many open tasks it waits on by finish to start.</summary>
public sealed record TaskRow(
    long Id,
    string Name,
    WorkStatus Status,
    int SubtaskCount,
    PersonSummary? Assignee = null,
    bool IsReviewed = false,
    bool IsToReassign = false,
    DateOnly? DueDate = null,
    DateOnly? OriginalDueDate = null,
    int PushCount = 0,
    int ShiftPushCount = 0,
    bool IsLate = false,
    bool IsPaused = false,
    string? StatusName = null,
    DateOnly? StartDate = null,
    int OpenBlockingCount = 0,
    bool IsMilestone = false);
