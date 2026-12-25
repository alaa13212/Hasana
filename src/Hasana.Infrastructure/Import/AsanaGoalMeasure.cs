using System.Text.Json.Nodes;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>How a crawled goal is measured in Hasana.</summary>
/// <param name="Value">The number it is at in Asana, in <paramref name="Measure" />; null for none.</param>
/// <param name="Loss">What the Import report says of the measure; null when it arrives as it was.</param>
internal sealed record AsanaGoalMeasure(GoalMeasure Measure, decimal? Value = null, ReportedLoss? Loss = null)
{
    private const string PERCENTAGE = "percentage";

    private const string CURRENCY = "currency";

    private const string BY_HAND = "manual";

    private const string BY_SUBGOALS = "subgoal_progress";

    private const string BY_MILESTONES = "project_milestone_completion";

    private const string BY_PROJECT_TASKS = "project_task_completion";

    private const string BY_TASKS = "task_completion";

    /// <summary>The figure Asana shows for the goal; null when it shows none.</summary>
    public string? FigureText { get; private init; }

    /// <summary>How far the goal is in Asana, one by hand with no number standing at its start; null for nowhere.</summary>
    public GoalStanding? Standing => (Value ?? (Measure.Kind.IsByHand() ? Measure.Start : null)) is { } current ? new GoalStanding(Measure, current) : null;

    /// <summary>The measure of a goal whose record holds <paramref name="metric" />, null for one without.</summary>
    public static AsanaGoalMeasure Of(JsonNode? metric) => metric is null ? new AsanaGoalMeasure(GoalMeasure.NONE) : Read(metric) with { FigureText = metric["current_display_value"].AsText().NullIfBlank() };

    private static AsanaGoalMeasure Read(JsonNode metric)
    {
        bool isPercentage = metric["unit"].AsText() == PERCENTAGE;
        decimal? current = NumberOf(metric["current_number_value"], isPercentage);
        string? source = metric["progress_source"].AsText();
        if (source == BY_MILESTONES)
            return new AsanaGoalMeasure(GoalMeasure.AverageOf(GoalMeasureKind.Milestones), isPercentage ? current : null);

        bool isSubgoals = source == BY_SUBGOALS;
        if (isSubgoals && isPercentage)
            return new AsanaGoalMeasure(GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), current);

        string? figure = metric["current_display_value"].AsText();
        decimal? start = NumberOf(metric["initial_number_value"], isPercentage) ?? (isPercentage ? 0 : null);
        decimal? target = NumberOf(metric["target_number_value"], isPercentage) ?? (isPercentage ? GoalMeasure.WHOLE : null);
        if (isSubgoals)
            start ??= 0;

        (ImportReportKind? loss, ImportReportKind dropped) = LossesOf(source);
        if (start is not { } from || target is not { } to || from == to)
            return new AsanaGoalMeasure(isSubgoals ? GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage) : GoalMeasure.NONE, Loss: new ReportedLoss(dropped, figure));

        string unit = metric["unit"].AsText() == CURRENCY ? metric["currency_code"].AsName(GoalMeasure.MAX_UNIT_LENGTH) : string.Empty;
        if (isSubgoals)
            return new AsanaGoalMeasure(new GoalMeasure(GoalMeasureKind.SubgoalSum, unit, from, to), current);

        GoalMeasure measure = new(isPercentage ? GoalMeasureKind.Percentage : GoalMeasureKind.Number, unit, from, to);
        return new AsanaGoalMeasure(measure, current, loss is { } kind ? new ReportedLoss(kind, figure) : null);
    }

    /// <summary>What the Import report says of a goal Asana measured by <paramref name="source" /> when it arrives measured by hand, null for nothing, and when Asana gave no start and target to measure between.</summary>
    private static (ImportReportKind? ByHand, ImportReportKind Dropped) LossesOf(string? source) => source switch
    {
        null or BY_HAND => (null, ImportReportKind.GoalByHandDropped),
        BY_SUBGOALS => (null, ImportReportKind.GoalSumMadeAverage),
        BY_PROJECT_TASKS => (ImportReportKind.GoalMeasuredByProjectTasks, ImportReportKind.GoalByProjectTasksDropped),
        BY_TASKS => (ImportReportKind.GoalMeasuredByTasks, ImportReportKind.GoalByTasksDropped),
        _ => (ImportReportKind.GoalMeasuredOutside, ImportReportKind.GoalByOutsideDropped),
    };

    /// <summary>The number of <paramref name="node" />, which Asana gives as a share of 1 for a percentage; null when it is none a goal takes.</summary>
    private static decimal? NumberOf(JsonNode? node, bool isPercentage)
    {
        if (node.AsNumber() is not { } number || Math.Abs(number) > GoalMeasure.MAX_NUMBER)
            return null;

        decimal rounded = decimal.Round(isPercentage ? number * GoalMeasure.WHOLE : number, GoalMeasure.MAX_DECIMALS);
        return GoalMeasure.Accepts(rounded) ? rounded : null;
    }
}
