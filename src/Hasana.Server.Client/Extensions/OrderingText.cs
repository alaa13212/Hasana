using Hasana.Domain;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What the order and the grouping of tasks are called.</summary>
public static class OrderingText
{
    /// <summary>"ascending" or "descending".</summary>
    public static string DirectionOf(this IStringLocalizer<Strings> localizer, TaskOrdering ordering) => localizer[ordering.IsRising ? "OrderRising" : "OrderFalling"];

    /// <summary>What <paramref name="ordering" /> goes by: the sort, or the name of its field among <paramref name="fields" />.</summary>
    public static string NameOf(this IStringLocalizer<Strings> localizer, TaskOrdering ordering, IEnumerable<INamed> fields) =>
        ordering.By == TaskSort.Field ? NameIn(fields, ordering.FieldId) : localizer.Name(ordering.By);

    /// <summary>What <paramref name="grouping" /> goes by: what every project has, or the name of its field among <paramref name="fields" />.</summary>
    public static string NameOf(this IStringLocalizer<Strings> localizer, TaskGrouping grouping, IEnumerable<INamed> fields) =>
        grouping.By == TaskGroupBy.Field ? NameIn(fields, grouping.FieldId) : localizer.Name(grouping.By);

    /// <summary><paramref name="ordering" /> as told once it changes, such as "Sorted by Due date, ascending".</summary>
    public static string SortedWords(this IStringLocalizer<Strings> localizer, TaskOrdering ordering, IEnumerable<INamed> fields) =>
        ordering == TaskOrdering.NONE ? localizer["InSectionOrder"] : localizer[ordering.IsRising ? "SortedRising" : "SortedFalling", localizer.NameOf(ordering, fields).Isolated()];

    private static string NameIn(IEnumerable<INamed> fields, long? fieldId) => fields.FirstOrDefault(field => field.Id == fieldId)?.Name ?? string.Empty;
}
