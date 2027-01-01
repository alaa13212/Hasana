using Hasana.Domain;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What the order and the grouping of tasks and of the items of a portfolio are called.</summary>
public static class OrderingText
{
    /// <summary>"ascending" or "descending".</summary>
    public static string DirectionOf(this IStringLocalizer<Strings> localizer, bool isRising) => localizer[isRising ? "OrderRising" : "OrderFalling"];

    /// <summary>What <paramref name="ordering" /> goes by: the sort, or the name of its field among <paramref name="fields" />.</summary>
    public static string NameOf(this IStringLocalizer<Strings> localizer, TaskOrdering ordering, IEnumerable<INamed> fields) =>
        ordering.By == TaskSort.Field ? NameIn(fields, ordering.FieldId) : localizer.Name(ordering.By);

    /// <summary>What <paramref name="grouping" /> goes by: what every project has, or the name of its field among <paramref name="fields" />.</summary>
    public static string NameOf(this IStringLocalizer<Strings> localizer, TaskGrouping grouping, IEnumerable<INamed> fields) =>
        grouping.By == TaskGroupBy.Field ? NameIn(fields, grouping.FieldId) : localizer.Name(grouping.By);

    /// <summary><paramref name="ordering" /> as told once it changes, such as "Sorted by Due date, ascending".</summary>
    public static string SortedWords(this IStringLocalizer<Strings> localizer, TaskOrdering ordering, IEnumerable<INamed> fields) =>
        ordering == TaskOrdering.NONE ? localizer["InSectionOrder"] : localizer.SortedWords(localizer.NameOf(ordering, fields), ordering.IsRising);

    /// <summary><paramref name="ordering" /> as told once it changes, such as "Sorted by Target finish, ascending".</summary>
    public static string SortedWords(this IStringLocalizer<Strings> localizer, PortfolioOrdering ordering) =>
        ordering == PortfolioOrdering.NONE ? localizer["InPortfolioOrder"] : localizer.SortedWords(localizer.Name(ordering.By), ordering.IsRising);

    private static string SortedWords(this IStringLocalizer<Strings> localizer, string name, bool isRising) => localizer[isRising ? "SortedRising" : "SortedFalling", name.Isolated()];

    private static string NameIn(IEnumerable<INamed> fields, long? fieldId) => fields.FirstOrDefault(field => field.Id == fieldId)?.Name ?? string.Empty;
}
