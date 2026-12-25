using System.Text.Json.Nodes;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>How a crawled goal is measured in Hasana.</summary>
/// <param name="Value">The number it is at by hand; null for one that is not measured by hand or at no number yet.</param>
/// <param name="Loss">What the Import report says of the measure; null when it arrives as it was.</param>
internal sealed record AsanaGoalMeasure(GoalMeasure Measure, decimal? Value = null, ReportedLoss? Loss = null)
{
    private const string PERCENTAGE = "percentage";

    private const string CURRENCY = "currency";

    /// <summary>The measure of a goal whose record holds <paramref name="metric" />, null for one without.</summary>
    public static AsanaGoalMeasure Of(JsonNode? metric)
    {
        if (metric is null)
            return new AsanaGoalMeasure(GoalMeasure.NONE);

        bool isPercentage = metric["unit"].AsText() == PERCENTAGE;
        string? source = metric["progress_source"].AsText();
        if (source == "project_milestone_completion")
            return new AsanaGoalMeasure(GoalMeasure.AverageOf(GoalMeasureKind.Milestones));

        bool isSubgoals = source == "subgoal_progress";
        if (isSubgoals && isPercentage)
            return new AsanaGoalMeasure(GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage));

        string? figure = metric["current_display_value"].AsText();
        decimal? start = NumberOf(metric["initial_number_value"], isPercentage) ?? (isPercentage ? 0 : null);
        decimal? target = NumberOf(metric["target_number_value"], isPercentage) ?? (isPercentage ? GoalMeasure.WHOLE : null);
        if (start is not { } from || target is not { } to || from == to)
            return new AsanaGoalMeasure(GoalMeasure.NONE, Loss: new ReportedLoss(ImportReportKind.GoalMeasureDropped, figure));

        string unit = metric["unit"].AsText() == CURRENCY ? metric["currency_code"].AsName(GoalMeasure.MAX_UNIT_LENGTH) : string.Empty;
        if (isSubgoals)
            return new AsanaGoalMeasure(new GoalMeasure(GoalMeasureKind.SubgoalSum, unit, from, to));

        GoalMeasure measure = new(isPercentage ? GoalMeasureKind.Percentage : GoalMeasureKind.Number, unit, from, to);
        ImportReportKind? loss = source switch
        {
            null or "manual" => null,
            "project_task_completion" => ImportReportKind.GoalMeasuredByProjectTasks,
            "task_completion" => ImportReportKind.GoalMeasuredByTasks,
            _ => ImportReportKind.GoalMeasuredOutside,
        };
        return new AsanaGoalMeasure(measure, NumberOf(metric["current_number_value"], isPercentage), loss is { } kind ? new ReportedLoss(kind, figure) : null);
    }

    /// <summary>The number of <paramref name="node" />, which Asana gives as a share of 1 for a percentage; null when it is none a goal takes.</summary>
    private static decimal? NumberOf(JsonNode? node, bool isPercentage)
    {
        if (node.AsNumber() is not { } number || Math.Abs(number) > GoalMeasure.MAX_NUMBER)
            return null;

        decimal rounded = decimal.Round(isPercentage ? number * GoalMeasure.WHOLE : number, GoalMeasure.MAX_DECIMALS);
        return GoalMeasure.Accepts(rounded) ? rounded : null;
    }
}
