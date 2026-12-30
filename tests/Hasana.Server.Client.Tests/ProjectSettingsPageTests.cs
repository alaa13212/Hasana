using Bunit;
using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectSettingsPageTests : LocalisedContextBase
{
    private static readonly PersonSummary OMAR = new(4242, "Omar Haddad", "omar@alnoor.example");

    private readonly StubChangeFeed _feed = new();

    public ProjectSettingsPageTests()
    {
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(_feed);
    }

    [Theory]
    [InlineData("en", "Project settings", "Review rules", "Visibility", "Delete project")]
    [InlineData("ar", "إعدادات المشروع", "قواعد المراجعة", "الرؤية", "حذف المشروع")]
    public void The_settings_stack_in_one_column_in_their_order_in_the_interface_language_and_fit_a_phone(string code, string heading, string rules, string visibility, string delete)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectSettingsPage> page = Show();

        Assert.Equal(heading, page.Find("h1").TextContent.Trim());
        Assert.Equal(["review-rules-section", "project-fields-section", "project-tags-section", "status-cadence-section", "project-visibility-section", "project-shift-mode-section", "delete-project-section"],
            page.FindAll("section[id]").Where(item => item.ParentElement?.ClassList.Contains("settings-page") == true).Select(item => item.Id));
        Assert.Equal(rules, page.Find("#review-rules-section h2").TextContent);
        Assert.Equal(visibility, page.Find("#project-visibility-section h2").TextContent);
        Assert.Equal(delete, page.Find("#delete-project-section h2").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Shifting dependents", "Consume buffer: only overlapping tasks move", "None: they keep their dates")]
    [InlineData("ar", "إزاحة المهام التابعة", "استهلاك الهامش: تتحرك المهام المتداخلة فقط", "بلا إزاحة: تبقى تواريخها")]
    public void Whoever_may_change_the_project_picks_its_Shift_mode_and_a_reader_sees_it_read_only(string code, string heading, string consume, string none)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default),
            DefaultServerAnswers.LAUNCH_SETTINGS with { ShiftMode = ShiftMode.ConsumeBuffer });

        IRenderedComponent<ProjectSettingsPage> page = Show();

        Assert.Equal(heading, page.Find("#project-shift-mode-section h2").TextContent);
        Assert.Contains(consume, page.Find("#project-shift-mode").TextContent);
        page.Find("#project-shift-mode").Change(((int)ShiftMode.MaintainBuffer).ToString(System.Globalization.CultureInfo.InvariantCulture));
        ShiftModeForm change = Assert.Single(Server.Sent<IProjectService, ShiftModeForm>(service => service.SetShiftModeAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, ShiftMode.MaintainBuffer), (change.ProjectId, change.ShiftMode));
        AssertFitsAPhone(page);

        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default),
            DefaultServerAnswers.LAUNCH_SETTINGS with { ShiftMode = ShiftMode.None, CanEdit = false });
        IRenderedComponent<ProjectSettingsPage> reader = Show();

        Assert.Empty(reader.FindAll("#project-shift-mode"));
        Assert.Equal(none, reader.Find("#project-shift-mode-text").TextContent);
    }

    [Fact]
    public void The_page_links_back_to_the_project()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectSettingsPage> page = Show();

        Assert.Equal(["/projects", $"/projects/{DefaultServerAnswers.LAUNCH}"], page.FindAll(".breadcrumbs a").Select(link => link.GetAttribute("href")));
    }

    [Fact]
    public void Whoever_may_change_the_project_edits_its_fields_and_tags_and_its_visibility()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectSettingsPage> page = Show();

        Assert.NotEmpty(page.FindAll("#new-field-open, #new-project-tag-open"));
        page.Find("#project-visibility").Change("1");
        ProjectVisibilityForm change = Assert.Single(Server.Sent<IProjectService, ProjectVisibilityForm>(service => service.SetVisibilityAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, ItemVisibility.Private), (change.ProjectId, change.Visibility));
    }

    [Theory]
    [InlineData("en", "Status cadence", "Weekly", "Every 2 weeks", "Monthly", "Off")]
    [InlineData("ar", "وتيرة تحديث الحالة", "أسبوعيًا", "كل أسبوعين", "شهريًا", "متوقفة")]
    public void Whoever_may_change_the_project_picks_its_Status_cadence(string code, string heading, string weekly, string fortnightly, string monthly, string off)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectSettingsPage> page = Show();

        Assert.Equal(heading, page.Find("#status-cadence-section h2").TextContent);
        Assert.Equal([weekly, fortnightly, monthly, off], page.FindAll("#status-cadence option").Select(option => option.TextContent.Trim()));
        Assert.Equal("1", page.Find("#status-cadence").GetAttribute("value"));
        page.Find("#status-cadence").Change("2");
        StatusCadenceForm change = Assert.Single(Server.Sent<IStatusUpdateService, StatusCadenceForm>(service => service.SetCadenceAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, StatusCadence.Monthly), (change.ProjectId, change.Cadence));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Monthly", "Only people who work on Art's projects can change this.")]
    [InlineData("ar", "شهريًا", "يستطيع تغيير هذا العاملون على مشاريع Art فقط.")]
    public void A_reader_sees_the_Status_cadence_read_only_and_a_Backlog_has_none(string code, string cadence, string note)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default), DefaultServerAnswers.LAUNCH_SETTINGS with { TeamName = "Art", CanEdit = false });
        Server.Answer<IStatusUpdateService, StatusCadenceView>(service => service.GetCadenceAsync(0, default), new StatusCadenceView(StatusCadence.Monthly, IsDelivery: true, CanEdit: false));

        IRenderedComponent<ProjectSettingsPage> page = Show();

        Assert.Empty(page.FindAll("#status-cadence"));
        Assert.Equal(cadence, page.Find("#status-cadence-text").TextContent);
        Assert.Equal(note, page.Find("#status-cadence-note").TextContent);

        Server.Answer<IStatusUpdateService, StatusCadenceView>(service => service.GetCadenceAsync(0, default), new StatusCadenceView(StatusCadence.EveryTwoWeeks, IsDelivery: false, CanEdit: true));
        Assert.Empty(Show().FindAll("#status-cadence-section"));
    }

    [Theory]
    [InlineData("en", "Private", "Only people who work on Art's projects can change this.", "Only the leads of Art, the leads of a team above it and workspace admins can delete this project.")]
    [InlineData("ar", "خاص", "يستطيع تغيير هذا العاملون على مشاريع Art فقط.", "يستطيع حذف هذا المشروع قادة Art وقادة أي فريق أعلى منه ومسؤولو مساحة العمل فقط.")]
    public void A_reader_who_may_change_nothing_sees_each_part_read_only_with_who_may_change_it(string code, string visibility, string changeNote, string deleteNote)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default),
            DefaultServerAnswers.LAUNCH_SETTINGS with { TeamName = "Art", Visibility = ItemVisibility.Private, CanEdit = false });
        Server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default), new ProjectReviewRules(true, false, [], false));

        IRenderedComponent<ProjectSettingsPage> page = Show();

        Assert.Empty(page.FindAll("#new-field-open, #new-project-tag-open, #project-visibility, #delete-project"));
        Assert.Equal(changeNote, page.Find("#project-fields-note").TextContent);
        Assert.Equal(changeNote, page.Find("#project-tags-note").TextContent);
        Assert.Equal(visibility, page.Find("#project-visibility-text").TextContent);
        Assert.Equal(changeNote, page.Find("#project-visibility-note").TextContent);
        Assert.Equal(deleteNote, page.Find("#delete-project-note").TextContent);
    }

    [Theory]
    [InlineData("en", "Delete project", "The project Launch and the tasks that live only in it are deleted", "for 30 days")]
    [InlineData("ar", "حذف المشروع", "يُحذف المشروع Launch", "خلال 30 يومًا")]
    public void Whoever_may_delete_the_project_confirms_before_it_goes_and_leaves_its_page(string code, string label, string intro, string days)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default), DefaultServerAnswers.LAUNCH_SETTINGS with { CanDelete = true });
        IRenderedComponent<ProjectSettingsPage> page = Show();

        Assert.Equal(label, page.Find("#delete-project").TextContent);
        Assert.Empty(page.FindAll("#delete-project-note"));
        Assert.Contains(intro, page.Find("#delete-project-dialog").TextContent, StringComparison.Ordinal);
        Assert.Contains(days, page.Find("#delete-project-dialog").TextContent, StringComparison.Ordinal);
        page.Find("#delete-project-confirm").Click();

        Assert.Equal([DefaultServerAnswers.LAUNCH], Server.Sent<IDeletionService, long>(service => service.DeleteProjectAsync(0, default)));
        Assert.EndsWith(ProjectsPage.ROUTE, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refused_deletion_says_why_and_keeps_the_page()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default), DefaultServerAnswers.LAUNCH_SETTINGS with { CanDelete = true });
        Server.Refuse<IDeletionService>(service => service.DeleteProjectAsync(0, default), Refusal.UnknownProject);
        IRenderedComponent<ProjectSettingsPage> page = Show();

        page.Find("#delete-project-confirm").Click();

        Assert.NotEmpty(page.Find("[role=alert]").TextContent);
        Assert.DoesNotContain(ProjectsPage.ROUTE + "?", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.NotEmpty(page.FindAll("#delete-project-section"));
    }

    [Fact]
    public void A_project_that_cannot_be_read_says_it_does_not_exist()
    {
        UseLanguage("en");
        Server.Refuse<IProjectService>(service => service.GetProjectSettingsAsync(0, default), Refusal.UnknownProject);

        Assert.Equal("This project does not exist.", Show().Find("h1").TextContent.Trim());
    }

    [Fact]
    public async Task A_change_of_the_project_elsewhere_shows_on_the_page()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectSettingsPage> page = Show();
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default),
            DefaultServerAnswers.LAUNCH_SETTINGS with { Visibility = ItemVisibility.Private });

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.Equal("1", page.Find("#project-visibility").GetAttribute("value"));
    }

    [Fact]
    public async Task A_member_removed_on_the_page_is_not_sent_again_as_Required_reviewer_while_a_change_being_made_to_the_rules_stays()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default), DefaultServerAnswers.LAUNCH_SETTINGS with { Visibility = ItemVisibility.Private });
        Server.Answer<IProjectService, IReadOnlyList<ProjectMemberSummary>>(service => service.GetMembersAsync(0, default), [new ProjectMemberSummary(OMAR.Id, OMAR.Name)]);
        AnswerRules(DefaultServerAnswers.SARA, OMAR);
        IRenderedComponent<ProjectSettingsPage> page = Show();
        page.Find("#approval-completes").Change(false);
        page.Find($"#required-reviewers-remove-{DefaultServerAnswers.SARA.Id}").Click();

        AnswerRules(DefaultServerAnswers.SARA);
        page.Find($"#remove-project-member-{OMAR.Id}").Click();
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.DoesNotContain(OMAR.Name, page.Find("#review-rules").TextContent, StringComparison.Ordinal);
        page.Find("#edit-review-rules-form").Submit();
        ReviewRulesForm sent = Assert.Single(Server.Sent<IProjectService, ReviewRulesForm>(service => service.SetReviewRulesAsync(default!, default)));
        Assert.False(sent.ShouldCompleteOnApproval);
        Assert.Empty(sent.RequiredReviewerIds);
    }

    private void AnswerRules(params PersonSummary[] required) =>
        Server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default), new ProjectReviewRules(true, false, required, true));

    private IRenderedComponent<ProjectSettingsPage> Show() =>
        Render<ProjectSettingsPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
}
