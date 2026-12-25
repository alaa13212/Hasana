using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>The page a default or its named views belong to: a project, a team's Intake or calendar, or the caller's own My Tasks or Inbox.</summary>
public sealed record SavedViewTarget
{
    [DefinedValue(Refusal.InvalidSavedViewTarget)]
    public SavedViewPage Page { get; set; }

    /// <summary>The project, for a <see cref="SavedViewPage.Project" /> page; null for any other.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The team, for an <see cref="SavedViewPage.Intake" /> or <see cref="SavedViewPage.TeamCalendar" /> page; null for any other.</summary>
    public long? TeamId { get; set; }

    /// <summary>Whether the page's default and views are the caller's own, which nobody else sees and no link names.</summary>
    public bool IsPersonal => Page is SavedViewPage.MyTasks or SavedViewPage.Inbox;

    /// <summary>Whether the page is named by what it needs: a project or a team where it takes one, and nothing else.</summary>
    public bool IsComplete => Page switch
    {
        SavedViewPage.Project => ProjectId is not null && TeamId is null,
        SavedViewPage.Intake or SavedViewPage.TeamCalendar => TeamId is not null && ProjectId is null,
        _ => ProjectId is null && TeamId is null,
    };
}
