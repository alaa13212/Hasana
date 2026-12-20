using Hasana.Domain.Capacity;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>How a Weekly capacity measure is named on screen and in an address.</summary>
public static class WeeklyCapacityMeasureText
{
    /// <summary>The name <paramref name="measure" /> is shown by: task count in the reader's language, or its field name.</summary>
    public static string MeasureLabel(this IStringLocalizer<Strings> localizer, WeeklyCapacityMeasure measure) =>
        measure.IsTaskCount ? localizer["TaskCount"] : measure.FieldName;

    /// <summary>The measure an address names by its field name: task count when it names none.</summary>
    public static WeeklyCapacityMeasure MeasureOfAddress(string? fieldName) =>
        string.IsNullOrEmpty(fieldName) ? WeeklyCapacityMeasure.TASK_COUNT : WeeklyCapacityMeasure.OfField(fieldName);

    /// <summary>The field name an address gives for <paramref name="measure" />: none for task count.</summary>
    public static string? AddressName(this WeeklyCapacityMeasure measure) => measure.IsTaskCount ? null : measure.FieldName;
}
