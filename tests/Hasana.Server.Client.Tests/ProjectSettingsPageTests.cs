using Bunit;
using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectSettingsPageTests : LocalisedContextBase
{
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
        Assert.Equal(["review-rules-section", "project-fields-section", "project-tags-section", "project-visibility-section", "project-shift-mode-section", "delete-project-section"],
            page.FindAll("section[id]").Where(item => item.ParentElement?.ClassList.Contains("max-w-3xl") == true).Select(item => item.Id));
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
        Assert.Equal((DefaultServerAnswers.LAUNCH, ProjectVisibility.Private), (change.ProjectId, change.Visibility));
    }

    [Theory]
    [InlineData("en", "Private", "Only people who work on Art's projects can change this.", "Only the leads of Art, the leads of a team above it and workspace admins can delete this project.")]
    [InlineData("ar", "خاص", "يستطيع تغيير هذا العاملون على مشاريع Art فقط.", "يستطيع حذف هذا المشروع قادة Art وقادة أي فريق أعلى منه ومديرو مساحة العمل فقط.")]
    public void A_reader_who_may_change_nothing_sees_each_part_read_only_with_who_may_change_it(string code, string visibility, string changeNote, string deleteNote)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default),
            DefaultServerAnswers.LAUNCH_SETTINGS with { TeamName = "Art", Visibility = ProjectVisibility.Private, CanEdit = false });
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
            DefaultServerAnswers.LAUNCH_SETTINGS with { Visibility = ProjectVisibility.Private });

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.Equal("1", page.Find("#project-visibility").GetAttribute("value"));
    }

    private IRenderedComponent<ProjectSettingsPage> Show() =>
        Render<ProjectSettingsPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
}
