using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;

namespace Hasana.Server.Client.Pages;

/// <summary>What a project's page asks of its project.</summary>
internal static class ProjectPageQuery
{
    /// <summary>What shows the project with <paramref name="projectId" /> as <paramref name="shown" /> says.</summary>
    public static ProjectQuery Of(long projectId, SavedViewSettings shown)
    {
        bool isTimeline = shown.Layout == ViewLayout.Timeline;
        bool isByDate = IsByDate(shown.Layout);
        return new ProjectQuery
        {
            ProjectId = projectId,
            Filter = isByDate ? CalendarPageBase.WithoutWindow(shown.CompletionFilter) : shown.CompletionFilter,
            WindowDays = shown.WindowDays,
            Since = shown.Since,
            Sort = isByDate ? TaskSort.Position : shown.Ordering.By,
            IsSortDescending = !isByDate && shown.IsSortDescending,
            SortFieldId = isByDate ? null : shown.Ordering.FieldId,
            Where = shown.Where,
            FieldIds = isByDate ? [] : shown.FieldIds,
            GroupFieldId = isByDate ? null : shown.Grouping.FieldId,
            Layout = shown.Layout,
            ShouldReadDateRights = isByDate,
            ShouldReadDependencies = isByDate,
            ShouldReadSubtasks = isTimeline,
            ShouldReadParentNames = shown.Layout == ViewLayout.Calendar,
        };
    }

    /// <summary>Whether a page that read its project before it knew its default asks again to show it as the default's <paramref name="settings" /> say.</summary>
    public static bool IsAskedAnewFor(SavedViewSettings settings) =>
        settings.Layout is not (ViewLayout.List or ViewLayout.Board) || settings.Grouping.FieldId is not null
        || !settings.IsSameBesidesLayout(new SavedViewSettings { IsDoneGrouped = settings.IsDoneGrouped, Grouping = settings.Grouping, HasTagsHidden = settings.HasTagsHidden });

    private static bool IsByDate(ViewLayout layout) => layout is ViewLayout.Timeline or ViewLayout.Calendar;
}
