using Hasana.Application.Filtering;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;
using Hasana.Infrastructure.ProjectTemplates;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers that carry a project's views between projects and project templates.</summary>
internal static class SavedViewExtensions
{
    /// <summary>The id a condition names in place of a section that did not come along.</summary>
    private const long MISSING_SECTION_ID = 0;

    /// <summary>
    ///     A new view of a project that belongs to nothing yet, with the name and everything the view holds but its fixed date, each section and Form its conditions name and each Custom field it shows, sorts or groups by
    ///     replaced as <paramref name="ids" /> say.
    /// </summary>
    public static SavedView Copy(this SavedView view, SetupIds ids)
    {
        SavedView copy = new() { Name = view.Name, IsDefault = view.IsDefault, Page = SavedViewPage.Project };
        FilterGroup? filter = FilterAddress.Read(view.FilterText);
        foreach (FilterCondition condition in filter?.AllConditions().Where(condition => condition.Field == FilterField.Form) ?? [])
            condition.RenameIds(ids.FormOf);

        SavedViewSettings settings = SavedViewSettings.From(view, filter);
        settings.FieldIds = settings.FieldIds.Where(ids.Fields.ContainsKey).Select(id => ids.Fields[id]).ToList();
        if (settings.GroupFieldId is { } groupedBy)
            settings.Grouping = ids.Fields.TryGetValue(groupedBy, out long groupId) ? TaskGrouping.ByField(groupId) : TaskGrouping.NONE;

        if (settings.SortFieldId is { } sortedBy)
            settings.Ordering = ids.Fields.TryGetValue(sortedBy, out long fieldId) ? settings.Ordering with { FieldId = fieldId } : TaskOrdering.NONE;

        settings.WriteTo(copy, ids.Sections);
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
            condition.RenameIds(id => sectionIds.GetValueOrDefault(id, MISSING_SECTION_ID));

        settings.ForPage(SavedViewPage.Project).WriteTo(view);
        view.Since = null;
    }
}
