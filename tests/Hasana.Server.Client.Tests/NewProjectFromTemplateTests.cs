using Bunit;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class NewProjectFromTemplateTests : LocalisedContextBase
{
    private static readonly SignedInPerson ME = new(DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.SAAD.Name, false, HasLetterShortcuts: true);

    public NewProjectFromTemplateTests()
    {
        TemplateAnswers.LetWorkOnProjects(Server);
        Server.Answer<IProjectTemplateService, IReadOnlyList<ProjectTemplateSummary>>(service => service.GetTemplatesAsync(default), TemplateAnswers.TEMPLATES);
        Server.Answer<IProjectTemplateService, long, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default),
            teamId => teamId == DefaultServerAnswers.ENGINEERING ? [DefaultServerAnswers.MONA] : [DefaultServerAnswers.HUDA, DefaultServerAnswers.SAAD]);
        Server.Answer<IProjectTemplateService, ProjectFromTemplate>(service => service.CreateProjectAsync(default!, default), new ProjectFromTemplate(301, [], [], 0));
    }

    [Theory]
    [InlineData("en", "Start from", "Blank project", "Project owner", "Start date", "Target finish")]
    [InlineData("ar", "ابدأ من", "مشروع فارغ", "مالك المشروع", "تاريخ البدء", "موعد الانتهاء المستهدف")]
    public void New_project_offers_the_templates_and_asks_what_a_project_from_one_needs(string code, string startFrom, string blank, string owner, string start, string finish)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);

        Assert.Equal(startFrom, LabelOf(page, "project-template"));
        Assert.Equal([blank, "إصدار (\u2068Art\u2069)", "Ideas box (\u2068الشخصيات\u2069)"], page.FindAll("#project-template option").Select(option => option.TextContent));
        page.Find("#project-template").Change("1");

        Assert.Equal(owner, page.LabelOf("project-owner"));
        Assert.Equal([start, finish], new[] { "project-start", "project-target-finish" }.Select(id => page.Find($"label[for={id}]").TextContent));
        Assert.Empty(page.FindAll("#project-kind, #project-visibility"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Choose a team.")]
    [InlineData("ar", "اختر فريقًا.")]
    public void A_project_without_a_team_asks_for_one_and_keeps_the_name(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);

        page.Find("#project-name").Change("Ideas");
        page.Find("#project-name").Closest("form")!.Submit();

        Assert.Equal(refusal, page.Find("#project-team-refusal").TextContent);
        Assert.Equal("Ideas", page.Find("#project-name").GetAttribute("value"));
        Assert.Empty(Server.Sent<IProjectService, NewProjectForm>(service => service.CreateProjectAsync(default!, default)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2")]
    public void The_only_team_a_person_works_in_is_picked_already(string? template)
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.ENGINEERING ? TemplateAnswers.WORKS_ON_PROJECTS : TeamRights.NONE));
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);

        if (template is not null)
            page.Find("#project-template").Change(template);

        Assert.Contains("Engineering", page.Find("#project-team").TextContent);
    }

    [Fact]
    public void A_retired_team_is_offered_no_new_project()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.Retiring(DefaultServerAnswers.TeamListWithRights(_ => TemplateAnswers.WORKS_ON_PROJECTS), DefaultServerAnswers.ENGINEERING));

        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);

        Assert.DoesNotContain("Engineering", page.OptionsOf("project-team"));
        page.Find("#project-template").Change("1");
        Assert.DoesNotContain("Engineering", page.OptionsOf("project-team"));
        Assert.Contains("Art", page.OptionsOf("project-team"));
    }

    [Fact]
    public void A_retired_team_is_not_offered_for_a_role_of_the_template()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.Retiring(DefaultServerAnswers.TeamListWithRights(_ => TemplateAnswers.WORKS_ON_PROJECTS), DefaultServerAnswers.ENGINEERING));
        Server.Answer<IProjectTemplateService, IReadOnlyList<ProjectTemplateSummary>>(service => service.GetTemplatesAsync(default), [TemplateAnswers.TEMPLATES[0] with { Roles = TemplateAnswers.WithRoles().Roles }]);
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);
        page.Find("#project-template").Change("1");

        page.Find($"#project-role-{TemplateAnswers.PRINTERS}").Click();

        IReadOnlyList<string> offered = page.FindAll($"#project-role-{TemplateAnswers.PRINTERS}-options .picker-option").Select(option => Flat(option.TextContent).Trim()).ToList();
        Assert.Contains(offered, name => name.StartsWith("Art", StringComparison.Ordinal));
        Assert.DoesNotContain(offered, name => name.StartsWith("Engineering", StringComparison.Ordinal));
    }

    [Fact]
    public void Creating_from_a_template_sends_the_answers_with_its_team_and_the_person_as_the_first_choice()
    {
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);
        page.Find("#project-name").Change("Release 2");
        page.Find("#project-template").Change("1");

        Assert.Equal("Release 2", page.Find("#project-name").GetAttribute("value"));
        page.Find("#create-project-form").Submit();

        ProjectFromTemplateForm sent = Assert.Single(Server.Sent<IProjectTemplateService, ProjectFromTemplateForm>(service => service.CreateProjectAsync(default!, default)));
        Assert.Equal((TemplateAnswers.RELEASE, "Release 2", (long?)DefaultServerAnswers.ART, (long?)ME.Id), (sent.TemplateId, sent.Name, sent.TeamId, sent.OwnerId));
        Assert.Equal((null, null), (sent.StartDate, sent.TargetFinish));
        Assert.EndsWith("/projects/301", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Another_team_brings_its_own_owners_and_a_backlog_takes_no_dates()
    {
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);
        page.Find("#project-template").Change("2");
        Assert.Empty(page.FindAll("#project-start, #project-target-finish"));

        page.Pick("project-team", 2);

        Assert.Single(page.OptionsOf("project-owner"));
        Assert.DoesNotContain(ME.Name, page.PickedIn("project-owner"), StringComparison.Ordinal);
    }

    [Fact]
    public void Going_back_to_a_blank_project_makes_one_the_usual_way()
    {
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);
        page.Find("#project-template").Change("1");
        page.Find("#project-name").Change("Plain");
        page.Find("#project-template").Change("0");
        page.Find("#create-project-form").Submit();

        Assert.Equal("Plain", Assert.Single(Server.Sent<IProjectService, NewProjectForm>(service => service.CreateProjectAsync(default!, default))).Name);
        Assert.Empty(Server.CallsTo<IProjectTemplateService>(service => service.CreateProjectAsync(default!, default)));
    }

    [Fact]
    public void Only_teams_whose_projects_the_person_works_on_are_offered_and_nobody_else_sees_templates()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.ENGINEERING ? TemplateAnswers.WORKS_ON_PROJECTS : TeamRights.NONE));
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);
        page.Find("#project-template").Change("1");
        Assert.Equal(["Engineering"], page.OptionsOf("project-team"));

        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));

        Assert.Empty(RenderSignedIn<ProjectsPage>(ME).FindAll("#project-template"));
    }

    [Theory]
    [InlineData("en", "Not added because they are deactivated: Omar, Lina", "Not added to portfolios you can't change: Games", "1 private portfolio was left out", "Open project")]
    [InlineData("ar", "لم يُضافوا لأن حساباتهم معطّلة: Omar، Lina", "لم يُضف إلى محافظ لا يمكنك تعديلها: Games", "استُبعدت محفظة خاصة واحدة", "فتح المشروع")]
    public void What_the_project_did_not_get_is_named_and_a_private_portfolio_only_counted(string code, string members, string portfolios, string count, string open)
    {
        UseLanguage(code);
        Server.Answer<IProjectTemplateService, ProjectFromTemplate>(service => service.CreateProjectAsync(default!, default), new ProjectFromTemplate(301, ["Omar", "Lina"], ["Games"], 1));
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);
        string address = Services.GetRequiredService<NavigationManager>().Uri;
        page.Find("#project-template").Change("1");
        page.Find("#project-name").Change("Release 2");
        page.Find("#create-project-form").Submit();

        Assert.Equal(address, Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Equal((members, portfolios, count), (Words(page, "#not-added-members"), Words(page, "#not-added-portfolios"), Words(page, "#not-added-private-portfolios")));
        Assert.Equal((open, "/projects/301"), (Words(page, "#open-made-project"), page.Find("#open-made-project").GetAttribute("href")));
    }

    [Theory]
    [InlineData("en", "Project roles", "Nobody for now")]
    [InlineData("ar", "أدوار المشروع", "لا أحد حاليًا")]
    public void Each_role_of_the_template_is_filled_with_a_person_or_a_team_or_skipped(string code, string heading, string nobody)
    {
        UseLanguage(code);
        Server.Answer<IProjectTemplateService, IReadOnlyList<ProjectTemplateSummary>>(service => service.GetTemplatesAsync(default),
            [TemplateAnswers.TEMPLATES[0] with { Roles = [.. TemplateAnswers.WithRoles().Roles, new TemplateRoleAnswer(723, "Studio")] }]);
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);
        Assert.Empty(page.FindAll("#project-roles"));
        page.Find("#project-template").Change("1");
        page.Find("#project-name").Change("Release 2");

        Assert.Equal(heading, page.Find("#project-roles legend").TextContent);
        Assert.Equal(nobody, page.Find("#project-role-723 bdi").TextContent);
        Fill(page, (TemplateAnswers.DESIGNER, DefaultServerAnswers.HUDA.Name));
        Fill(page, (TemplateAnswers.PRINTERS, "Art"));
        AssertFitsAPhone(page);
        page.Find("#create-project-form").Submit();

        ProjectFromTemplateForm sent = Assert.Single(Server.Sent<IProjectTemplateService, ProjectFromTemplateForm>(service => service.CreateProjectAsync(default!, default)));
        Assert.Equal([new TemplateRoleFill(TemplateAnswers.DESIGNER, PersonId: DefaultServerAnswers.HUDA.Id), new TemplateRoleFill(TemplateAnswers.PRINTERS, TeamId: DefaultServerAnswers.ART)],
            sent.Roles.Where(fill => fill.IsFilled));
    }

    [Theory]
    [InlineData("en", "Not shown as project roles because they can't read the project: Lina", "The project starts with the usual review rules, because only a lead of its team, or of a team above it, can set the template's.",
        "Not added as required reviewers because they are deactivated: Huda",
        "Forms that assign nobody until you set their place: Banner", "Rules that need fixing: Hand over", "Task templates that came without everything they hold: Trailer")]
    [InlineData("ar", "لم يظهروا ضمن أدوار المشروع لأنهم لا يستطيعون قراءته: Lina", "يبدأ المشروع بقواعد المراجعة المعتادة، لأن قواعد القالب لا يضعها إلا قائد فريق المشروع أو قائد فريق أعلى منه.",
        "لم يُضافوا كمراجعين إلزاميين لأن حساباتهم معطّلة: Huda",
        "نماذج لا تُسند إلى أحد حتى تحدد مكانها: Banner", "قواعد تحتاج إلى إصلاح: Hand over", "قوالب مهام وصلت دون كل ما فيها: Trailer")]
    public void Whoever_makes_the_project_is_told_what_waits_for_them_in_it(string code, string roles, string review, string reviewers, string forms, string rules, string taskTemplates)
    {
        UseLanguage(code);
        Server.Answer<IProjectTemplateService, ProjectFromTemplate>(service => service.CreateProjectAsync(default!, default), new ProjectFromTemplate(301, [], [], 0)
        {
            LeftOutRolePeople = ["Lina"],
            HasUsualReviewRules = true,
            LeftOutReviewers = ["Huda"],
            FormsWithoutTeam = ["Banner"],
            RulesToFix = ["Hand over"],
            PartialTaskTemplates = ["Trailer"],
        });
        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);
        page.Find("#project-template").Change("1");
        page.Find("#project-name").Change("Release 2");
        page.Find("#create-project-form").Submit();

        Assert.Equal([roles, review, reviewers, forms, rules, taskTemplates],
            new[] { "#not-added-roles", "#usual-review-rules", "#not-added-reviewers", "#forms-without-team", "#rules-to-fix", "#partial-task-templates" }.Select(selector => Words(page, selector)));
        AssertFitsAPhone(page);
    }

    private static void Fill(IRenderedComponent<ProjectsPage> page, (long RoleId, string Name) role)
    {
        page.Find($"#project-role-{role.RoleId}").Click();
        page.FindAll($"#project-role-{role.RoleId}-options .picker-option").First(option => Flat(option.TextContent).Trim().StartsWith(role.Name, StringComparison.Ordinal)).Click();
    }

    private static string LabelOf(IRenderedComponent<ProjectsPage> page, string id) => page.Find($"#{id}").Closest("label")!.QuerySelector(".label")!.TextContent;

    private static string Words(IRenderedComponent<ProjectsPage> page, string selector) => Flat(page.Find(selector).TextContent).Trim().Replace(" ,", ",", StringComparison.Ordinal);
}
