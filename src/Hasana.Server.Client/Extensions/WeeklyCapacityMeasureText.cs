using Hasana.Domain.Capacity;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>How a Weekly capacity measure is named on screen and in an address.</summary>
public static class WeeklyCapacityMeasureText
{
    /// <summary>The name <paramref name="measure" /> is shown by: task count in the reader's language, or its field name, with hours beside that of a Duration field.</summary>
    public static string MeasureLabel(this IStringLocalizer<Strings> localizer, WeeklyCapacityMeasure measure) =>
        measure.Kind switch
        {
            WeeklyCapacityMeasureKind.TaskCount => localizer["TaskCount"],
            WeeklyCapacityMeasureKind.DurationField => localizer["MeasureInHours", measure.FieldName.Isolated()],
            _ => measure.FieldName,
        };

    /// <summary>The measure an address names by <paramref name="number" />, the name of a Number field, or by <paramref name="duration" />, that of a Duration field: task count when it names neither.</summary>
    public static WeeklyCapacityMeasure MeasureOfAddress(string? number, string? duration)
    {
        if (!string.IsNullOrEmpty(duration))
            return WeeklyCapacityMeasure.OfDuration(duration);

        return string.IsNullOrEmpty(number) ? WeeklyCapacityMeasure.TASK_COUNT : WeeklyCapacityMeasure.OfNumber(number);
    }
}
