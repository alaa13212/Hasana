using Hasana.Application.Decisions;
using Hasana.Application.Reviews;
using Hasana.Domain.Calendar;

namespace Hasana.Application.Tasks;

/// <summary>What a <see cref="DuePauseView" /> is read from.</summary>
public sealed record DuePauseFacts(DateTimeOffset PausedAt, DateOnly? DueDate, WorkReviewView? Review, IReadOnlyList<DecisionRequestView> Decisions, WorkingCalendar Calendar);
