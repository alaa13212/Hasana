using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Views;

/// <summary>A named record of a page's layout, filter, sort, grouping and shown Tags and Custom fields; the page's default is the one with <see cref="IsDefault" />.</summary>
[Index(nameof(ProjectId))]
[Index(nameof(TeamId))]
[Index(nameof(ProjectTemplateId))]
[Index(nameof(OwnerId))]
public sealed class SavedView
{
    /// <summary>The name a page's default gets when it is first saved.</summary>
    public const string DEFAULT_NAME = "Default";

    /// <summary>The longest name a view has.</summary>
    public const int MAX_NAME_LENGTH = 100;

    public long Id { get; set; }

    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = DEFAULT_NAME;

    /// <summary>Whether this is the default of its page, of which a page has one for its project, project template, team or owner.</summary>
    public bool IsDefault { get; set; }

    public SavedViewPage Page { get; set; }

    /// <summary>The project of a <see cref="SavedViewPage.Project" /> page; null for a view of a project template.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The project template that gives the view to the projects made from it; null for a view of a page.</summary>
    public long? ProjectTemplateId { get; set; }

    /// <summary>The team of an <see cref="SavedViewPage.Intake" /> or <see cref="SavedViewPage.TeamCalendar" /> page.</summary>
    public long? TeamId { get; set; }

    /// <summary>The person a personal view belongs to; null for one shared by everyone who opens the page.</summary>
    public long? OwnerId { get; set; }

    public ViewLayout Layout { get; set; }

    /// <summary>What a <see cref="ViewLayout.Calendar" /> layout or a <see cref="SavedViewPage.TeamCalendar" /> page shows at a time; null for any other layout, and for a month on a team's calendar.</summary>
    public CalendarSpan? CalendarSpan { get; set; }

    /// <summary>Which tasks a project page or a calendar shows by whether they are completed; null for the page's own default, which on a project goes by its kind and <see cref="Layout" />.</summary>
    public TaskFilter? CompletionFilter { get; set; }

    public int? WindowDays { get; set; }

    public DateOnly? Since { get; set; }

    /// <summary>The filter builder's conditions as a filter address writes them; null for none.</summary>
    public string? FilterText { get; set; }

    public TaskSort Sort { get; set; }

    public bool IsSortDescending { get; set; }

    /// <summary>The id of the Custom field sorted by, of the project or of the project template that gives the view; null for any other sort.</summary>
    public long? SortFieldId { get; set; }

    /// <summary>Whether the closed tasks gather into one Done group.</summary>
    public bool IsDoneGrouped { get; set; }

    /// <summary>What a project's tasks are grouped by inside each section.</summary>
    public TaskGroupBy GroupBy { get; set; }

    /// <summary>The id of the Dropdown, Date or Duration field grouped by, of the project or of the project template that gives the view; null for any other grouping.</summary>
    public long? GroupFieldId { get; set; }

    /// <summary>Whether a project's tasks show without their Tags.</summary>
    public bool HasTagsHidden { get; set; }

    /// <summary>The ids of the Custom fields a project's List shows as columns, or of the fields of the project template that gives the view.</summary>
    public List<long> FieldIds { get; set; } = new();

    /// <summary>The queue the Inbox opens on, for an <see cref="SavedViewPage.Inbox" /> page.</summary>
    public InboxQueue? Queue { get; set; }

    public DateTimeOffset SavedAt { get; set; }

    public Project? Project { get; set; }

    public ProjectTemplate? ProjectTemplate { get; set; }

    public Team? Team { get; set; }

    public Person? Owner { get; set; }

    /// <summary>The name of the <paramref name="number" />th default of a page that nobody named: <see cref="DEFAULT_NAME" />, with the number from the second on.</summary>
    public static string DefaultNameOf(int number) => number == 1 ? DEFAULT_NAME : $"{DEFAULT_NAME} {number.ToInvariantString()}";

    /// <summary>Whether <paramref name="name" /> is one that <see cref="DefaultNameOf" /> gives.</summary>
    public static bool IsDefaultName(string name) =>
        name == DEFAULT_NAME || (name.StartsWith($"{DEFAULT_NAME} ", StringComparison.Ordinal) && int.TryParse(name[DEFAULT_NAME.Length..], NumberStyles.AllowLeadingWhite, CultureInfo.InvariantCulture, out int number) && name == DefaultNameOf(number));
}
