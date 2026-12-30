using System.ComponentModel;
using System.Text.Json.Serialization;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Capacity;

namespace Hasana.Application.Workload;

/// <summary>What opening a team's or a portfolio's Workload asks.</summary>
public sealed class WorkloadQuery
{
    /// <summary>The weeks a Workload shows until another number is asked.</summary>
    public const int DEFAULT_WEEKS = 8;

    /// <summary>The most weeks one read covers.</summary>
    public const int MAX_WEEKS = 26;

    /// <summary>The team or portfolio the Workload is opened on.</summary>
    [Description("The team or portfolio to open it on: a kind and its id.")]
    [Needed]
    public WorkloadScope Scope { get; set; }

    /// <summary>A day of the first week shown; null for the current week.</summary>
    [Description("A day of the first week; this week when left out.")]
    public DateOnly? From { get; set; }

    [Description("How many weeks, at most 26.")]
    public int Weeks { get; set; } = DEFAULT_WEEKS;

    /// <summary>Whether the Workload counts tasks or sums a Number or a Duration field.</summary>
    [DefinedValue(Refusal.UnknownWeeklyCapacityMeasure)]
    [Description("Whether to count tasks or to sum a Number field or, in hours, a Duration one.")]
    public WeeklyCapacityMeasureKind Kind { get; set; }

    /// <summary>The custom field name summed, matched across projects ignoring case; empty for task count.</summary>
    [Description("The name of the custom field to sum, with NumberField or DurationField.")]
    public string FieldName { get; set; } = string.Empty;

    /// <summary>The measure the Workload is in.</summary>
    [JsonIgnore]
    public WeeklyCapacityMeasure Measure => new(Kind, FieldName);

    /// <summary>Asks for the Workload in <paramref name="measure" />.</summary>
    public WorkloadQuery MeasuredIn(WeeklyCapacityMeasure measure)
    {
        Kind = measure.Kind;
        FieldName = measure.FieldName;
        return this;
    }
}
