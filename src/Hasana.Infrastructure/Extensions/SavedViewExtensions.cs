using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Application.Views;
using Hasana.Domain.Views;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers that carry a project's views between projects and project templates.</summary>
internal static class SavedViewExtensions
{
    /// <summary>The id a condition names in place of a section that did not come along.</summary>
    private const long MISSING_SECTION_ID = 0;

    /// <summary>
    ///     A new view of a project that belongs to nothing yet, with the name and everything the view holds but its fixed date, each section its conditions name replaced as
    ///     <paramref name="sectionIds" /> says.
    /// </summary>
    public static SavedView Copy(this SavedView view, IReadOnlyDictionary<long, long> sectionIds)
    {
        SavedView copy = new() { Name = view.Name, IsDefault = view.IsDefault, Page = SavedViewPage.Project };
        SavedViewSettings.From(view, FilterAddress.Read(view.FilterText)).WriteTo(copy, sectionIds);
        return copy;
    }

    /// <summary>
    ///     Puts these settings, without the fixed date closed tasks are shown since, into <paramref name="view" />, each section their conditions name replaced as <paramref name="sectionIds" /> says; one it does not name
    ///     becomes a section that is gone.
    /// </summary>
    public static void WriteTo(this SavedViewSettings settings, SavedView view, IReadOnlyDictionary<long, long> sectionIds)
    {
        IEnumerable<FilterCondition> conditions = settings.Where?.AllConditions() ?? [];
        foreach (FilterCondition condition in conditions.Where(condition => condition.Field == FilterField.Section))
            condition.Values = condition.NamedIds().Select(id => sectionIds.GetValueOrDefault(id, MISSING_SECTION_ID).ToString(CultureInfo.InvariantCulture)).ToList();

        settings.ForPage(SavedViewPage.Project).WriteTo(view);
        view.Since = null;
    }
}
