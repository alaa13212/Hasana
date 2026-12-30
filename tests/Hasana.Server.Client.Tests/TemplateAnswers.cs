using Hasana.Application.Changes;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using TaskTemplateSummary = Hasana.Application.TaskTemplates.TaskTemplateSummary;

namespace Hasana.Server.Client.Tests;

/// <summary>The project templates the fake server holds in the tests of the template screens.</summary>
internal static class TemplateAnswers
{
    public const long RELEASE = 71;
    public const long IDEAS = 72;
    public const long TODO = 711;
    public const long REVIEW = 712;

    /// <summary>The Template roles of <see cref="WithRoles" />.</summary>
    public const long DESIGNER = 721;
    public const long PRINTERS = 722;

    /// <summary>Its Forms and its Rule.</summary>
    public const long BANNER = 731;
    public const long VIDEO = 732;
    public const long HAND_OVER = 741;

    public static readonly TeamRights WORKS_ON_PROJECTS = new(TeamRole.Member, TeamRight.WorkOnProjects);

    public static readonly DateTimeOffset CHANGED = new(2026, 7, 1, 9, 0, 0, TimeSpan.Zero);

    public static readonly IReadOnlyList<ProjectTemplateSummary> TEMPLATES =
    [
        new(RELEASE, "إصدار", ProjectKind.Delivery, ItemVisibility.Private, DefaultServerAnswers.ART, "Art"),
        new(IDEAS, "Ideas box", ProjectKind.Backlog, ItemVisibility.Public, DefaultServerAnswers.CHARACTERS, "الشخصيات"),
    ];

    /// <summary>What the Rules of a template name: its section and its two Template roles.</summary>
    public static readonly RuleChoices CHOICES = new([new RuleSection(TODO, "To do")], [DefaultServerAnswers.HUDA], [new FilterChoice(DefaultServerAnswers.ART, "Art")], [], [])
    {
        Roles = [new FilterChoice(DESIGNER, "Designer"), new FilterChoice(PRINTERS, "المطبعة")],
    };

    /// <summary>A Rule that assigns a task to whoever fills one Template role once whoever fills the other has it.</summary>
    public static readonly RuleView RULE = new(HAND_OVER, "Hand over", IsOn: true, new RuleTrigger(RuleTriggerKind.AssignedToTeam, RuleTriggerChoice.Chosen, null, null) { RoleId = PRINTERS },
        [RuleEffect.Of(RuleActionKind.Assign) with { RoleId = DESIGNER }]);

    /// <summary>Two Forms, a Rule and a Task template.</summary>
    public static readonly ProjectTemplateParts PARTS = new([new TemplateFormSummary(BANNER, "Banner request", true), new TemplateFormSummary(VIDEO, "طلب فيديو", false)], RulesOf(RULE),
        [new TaskTemplateSummary(TaskTemplateAnswers.TRAILER, "مقطع دعائي", "Cut the trailer", 3)]);

    /// <summary>Has the reader work on the projects of every team.</summary>
    public static void LetWorkOnProjects(FakeRemoteServer server) =>
        DefaultServerAnswers.AnswerRights(server, _ => WORKS_ON_PROJECTS);

    /// <summary>Has the server hold <paramref name="parts" /> in every template, beside the usual review rules.</summary>
    public static void AnswerParts(FakeRemoteServer server, ProjectTemplateParts parts)
    {
        server.Answer<IProjectTemplateService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default), new ProjectReviewRules(true, false, [], true));
        server.Answer<IProjectTemplateService, IReadOnlyList<PersonSummary>>(service => service.GetReviewerCandidatesAsync(0, default), [DefaultServerAnswers.SARA]);
        server.Answer<IProjectTemplatePartService, ProjectTemplateParts>(service => service.GetPartsAsync(0, default), parts);
        server.Answer<IProjectTemplatePartService, ProjectRules>(service => service.GetRulesAsync(0, default), parts.Rules);
        server.Answer<IProjectTemplatePartService, RuleChoices>(service => service.GetRuleChoicesAsync(0, null, default), CHOICES);
    }

    /// <summary>The Rules of a template that the reader changes.</summary>
    public static ProjectRules RulesOf(params RuleView[] rules) => new(RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID), "إصدار", CanChange: true, IsPaused: false, CHOICES, rules);

    /// <summary>The template with two Template roles.</summary>
    public static ProjectTemplateDetail WithRoles() => Release() with { Roles = [new TemplateRoleAnswer(DESIGNER, "Designer"), new TemplateRoleAnswer(PRINTERS, "المطبعة")] };

    /// <summary>A template that holds one of everything, as whoever may change it reads it.</summary>
    public static ProjectTemplateDetail Release() => new()
    {
        Id = RELEASE,
        Version = 4,
        Name = "إصدار",
        Kind = ProjectKind.Delivery,
        Visibility = ItemVisibility.Private,
        TeamId = DefaultServerAnswers.ART,
        TeamName = "Art",
        ProjectVisibility = ItemVisibility.Private,
        Description = "Ship **it**",
        DescriptionHtml = "<p>Ship <strong>it</strong></p>",
        ShiftMode = ShiftMode.MaintainBuffer,
        StatusCadence = StatusCadence.Weekly,
        Sections = [new TemplateSectionAnswer(TODO, "To do"), new TemplateSectionAnswer(REVIEW, "مراجعة")],
        Fields = [new TemplateFieldForm { Name = "Platform", Kind = CustomFieldKind.Dropdown, OptionNames = ["iOS", "Android"] }, new TemplateFieldForm { Name = "Points", Kind = CustomFieldKind.Number }],
        Tags = [new TagSummary(5, "Bug", TagColour.Red)],
        Views = [new TemplateViewForm { Name = "Board first", IsDefault = true, Settings = new SavedViewSettings { Layout = ViewLayout.Board, WindowDays = 9 } }, new TemplateViewForm { Name = "Plan" }],
        Members = [new TemplateMemberSummary(DefaultServerAnswers.HUDA.Id, DefaultServerAnswers.HUDA.Name, false), new TemplateMemberSummary(99, "Omar Haddad", true)],
        Portfolios = [DefaultServerAnswers.PORTFOLIOS[0]],
        PrivatePortfolioCount = 1,
        CanChange = true,
        LastChange = new LastChange("Sara", CHANGED, false),
    };
}
