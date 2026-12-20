using Hasana.Application.Tasks;

namespace Hasana.Application.Agents;

/// <summary>
///     What an agent changing a task's dates asks: <c>Due</c> and <c>Start</c>, the new dates, each left out to keep it and with its
///     date left out to clear it, a kept Start date still following the Due date where the task asks for it. <c>ReasonPreset</c>,
///     a preset reason from Organisation settings or Other, and <c>ReasonText</c> are optional and go with a new Due date.
/// </summary>
public sealed record AgentDatesChange(long TaskId, DateUpdate? Due = null, DateUpdate? Start = null, string? ReasonPreset = null, string ReasonText = "");
