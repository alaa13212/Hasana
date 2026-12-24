using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Templates;

namespace Hasana.Server.Client.Tests;

/// <summary>The Task templates the fake server holds in the tests of their screens.</summary>
internal static class TaskTemplateAnswers
{
    public const long TRAILER = 91;
    public const long HIRE = 92;

    public static readonly DateTimeOffset CHANGED = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    public static readonly TaskTemplateProject PROJECT = new(DefaultServerAnswers.LAUNCH, "Launch", DefaultServerAnswers.CHARACTERS, "الشخصيات");

    public static readonly ProjectTaskTemplates TEMPLATES = new(PROJECT, true, [new TaskTemplateSummary(TRAILER, "مقطع دعائي", "Cut the trailer", 3), new TaskTemplateSummary(HIRE, "Hire", "Hire", 0)]);

    public static readonly IReadOnlyList<TeamChoice> TEAMS =
    [
        new(DefaultServerAnswers.ART, "Art", [DefaultServerAnswers.SAAD]),
        new(DefaultServerAnswers.CHARACTERS, "الشخصيات", [DefaultServerAnswers.HUDA, DefaultServerAnswers.MONA]),
    ];

    /// <summary>A template of a task with two subtasks, the first with one of its own, as whoever may change it reads it.</summary>
    public static TaskTemplateDetail Trailer() => new()
    {
        Id = TRAILER,
        Version = 4,
        Name = "مقطع دعائي",
        Project = PROJECT,
        Tasks =
        [
            Named("Cut the trailer", 0) with { Assignee = TemplateAssignee.USER, StartAfter = 0, DueAfter = 5, Description = "Use **new** shots", DescriptionHtml = "<p>Use <strong>new</strong> shots</p>" },
            Named("Pick shots", 1) with { Assignee = TemplateAssignee.Person(DefaultServerAnswers.HUDA.Id, DefaultServerAnswers.CHARACTERS), PersonName = DefaultServerAnswers.HUDA.Name, TeamName = "الشخصيات", DueAfter = 1 },
            Named("ترتيب اللقطات", 2) with { Assignee = TemplateAssignee.Team(DefaultServerAnswers.ART), TeamName = "Art", DueAfter = 0 },
            Named("Mix sound", 1) with { Assignee = TemplateAssignee.Person(99, DefaultServerAnswers.ART), PersonName = "Omar Haddad", TeamName = "Art", IsPersonGone = true },
        ],
        CanChange = true,
        LastChange = new TemplateChange("Sara", CHANGED, false),
    };

    private static TemplateTaskView Named(string name, int depth) => new()
    {
        Depth = depth,
        Name = name,
        Description = string.Empty,
        DescriptionHtml = string.Empty,
        StartAfter = null,
        DueAfter = null,
        Assignee = TemplateAssignee.NOBODY,
        PersonName = null,
        TeamName = null,
        IsPersonGone = false,
    };
}
