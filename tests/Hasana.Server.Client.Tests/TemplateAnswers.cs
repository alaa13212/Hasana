using Hasana.Application.ProjectTemplates;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Templates;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Client.Tests;

/// <summary>The project templates the fake server holds in the tests of the template screens.</summary>
internal static class TemplateAnswers
{
    public const long RELEASE = 71;
    public const long IDEAS = 72;
    public const long TODO = 711;
    public const long REVIEW = 712;

    public static readonly TeamRights WORKS_ON_PROJECTS = new(TeamRole.Member, TeamRight.WorkOnProjects);

    public static readonly DateTimeOffset CHANGED = new(2026, 7, 1, 9, 0, 0, TimeSpan.Zero);

    public static readonly IReadOnlyList<ProjectTemplateSummary> TEMPLATES =
    [
        new(RELEASE, "إصدار", ProjectKind.Delivery, ItemVisibility.Private, DefaultServerAnswers.ART, "Art"),
        new(IDEAS, "Ideas box", ProjectKind.Backlog, ItemVisibility.Public, DefaultServerAnswers.CHARACTERS, "الشخصيات"),
    ];

    /// <summary>Has the reader work on the projects of every team.</summary>
    public static void LetWorkOnProjects(FakeRemoteServer server) =>
        server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => WORKS_ON_PROJECTS));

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
        LastChange = new TemplateChange("Sara", CHANGED, false),
    };
}
