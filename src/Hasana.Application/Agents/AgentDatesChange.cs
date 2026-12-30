using System.ComponentModel;
using Hasana.Application.Tasks;

namespace Hasana.Application.Agents;

/// <summary>
///     What an agent changing the dates of one task or several asks: <c>Due</c> and <c>Start</c>, each left out to keep it and with its date left out to clear it,
///     a kept Start date still following the Due date where a task asks for it. <c>ReasonPreset</c>, a preset reason or Other, and <c>ReasonText</c> go with a new Due date.
/// </summary>
public sealed record AgentDatesChange(
    [property: Description(AgentTaskText.ONE)]
    long? TaskId = null,
    [property: Description("The new Due date; no date clears it.")]
    DateUpdate? Due = null,
    [property: Description("The new Start date; no date clears it.")]
    DateUpdate? Start = null,
    [property: Description("A preset reason for a new Due date, or Other.")]
    string? ReasonPreset = null,
    [property: Description("The reason in words.")]
    string ReasonText = "",
    [property: Description(AgentTaskText.SEVERAL)]
    IReadOnlyList<long>? TaskIds = null);
