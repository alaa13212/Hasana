using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectRolesScreenTests : LocalisedContextBase
{
    private static readonly PersonSummary HUDA = new(9, "Huda Nasser", "h@alnoor.example");

    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private readonly StubBrowserFiles _files = new();

    public ProjectRolesScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserFiles>(_files);
        Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DefaultServerAnswers.POSTED));
    }

    [Theory]
    [InlineData("en", "Add role", "Change the role of Huda Nasser", "Remove the role of Huda Nasser")]
    [InlineData("ar", "إضافة دور", "تغيير دور Huda Nasser", "إزالة دور Huda Nasser")]
    public void The_roles_are_listed_as_the_server_orders_them_with_ways_to_change_them(string code, string add, string edit, string remove)
    {
        UseLanguage(code);
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { Roles = [new ProjectRoleView(MONA, "Delivery"), new ProjectRoleView(HUDA, "Design")] });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["Mona Al-Saud Delivery", "Huda Nasser Design"],
            page.FindAll("#project-roles .list-col-grow").Select(row => string.Join(' ', row.QuerySelectorAll(":scope > a, :scope > span").Select(span => span.TextContent.Trim()))));
        Assert.Equal(add, page.Find("#add-project-role").TextContent.Trim());
        Assert.Equal(edit, Unisolated(page.Find("#project-role-9").GetAttribute("title")!));
        Assert.Equal(remove, Unisolated(page.Find("#remove-project-role-9").GetAttribute("aria-label")!));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_reader_sees_the_roles_and_Key_resources_and_changes_neither()
    {
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            CanEdit = false,
            Roles = [new ProjectRoleView(HUDA, "Design")],
            KeyResources = [Resource() with { CanRemove = false }],
        });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains("Design", page.Find("#project-roles").TextContent);
        Assert.Single(page.FindAll("#key-resources-4"));
        Assert.Empty(page.FindAll("#project-roles-card button, #project-key-resources-card button, #key-resource-attach"));
    }

    [Fact]
    public void A_project_with_neither_offers_an_editor_one_low_line_to_add_each_and_shows_a_reader_nothing()
    {
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["project-roles-card", "project-key-resources-card"], page.FindAll(".overview-side > .is-empty").Select(card => card.Id));
        Assert.NotEmpty(page.FindAll("#add-project-role"));
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { CanEdit = false });
        Assert.Empty(Show().FindAll("#project-roles-card, #project-key-resources-card"));
    }

    [Fact]
    public void A_role_is_given_to_a_reader_who_holds_none()
    {
        Server.Answer<IProjectRoleService, IReadOnlyList<PersonSummary>>(service => service.GetRoleCandidatesAsync(0, default), new[] { HUDA, MONA });
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { Roles = [new ProjectRoleView(HUDA, "Design")] });
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["Mona Al-Saud"], page.OptionsOf("add-project-role"));
        page.Pick("add-project-role", 0);
        page.EnterName("project-role-8-name", "Delivery");

        ProjectRoleForm sent = Assert.Single(Server.Sent<IProjectRoleService, ProjectRoleForm>(service => service.SetRoleAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, (long?)MONA.Id, "Delivery"), (sent.ProjectId, sent.PersonId, sent.Label));
    }

    [Fact]
    public void A_role_is_relabelled_and_removed()
    {
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { Roles = [new ProjectRoleView(HUDA, "Design")] });
        IRenderedComponent<ProjectPage> page = Show();

        page.Rename("project-role-9", "Design and QA");
        page.Find("#remove-project-role-9").Click();

        ProjectRoleForm sent = Assert.Single(Server.Sent<IProjectRoleService, ProjectRoleForm>(service => service.SetRoleAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, (long?)9, "Design and QA"), (sent.ProjectId, sent.PersonId, sent.Label));
        Assert.Single(Server.CallsTo<IProjectRoleService>(service => service.RemoveRoleAsync(0, 0, default)));
    }

    [Fact]
    public void A_person_given_no_words_for_their_role_leaves_the_list_again()
    {
        Server.Answer<IProjectRoleService, IReadOnlyList<PersonSummary>>(service => service.GetRoleCandidatesAsync(0, default), new[] { MONA });
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { Roles = [new ProjectRoleView(HUDA, "Design")] });
        IRenderedComponent<ProjectPage> page = Show();
        page.Pick("add-project-role", 0);

        page.EnterName("project-role-8-name", string.Empty);

        Assert.DoesNotContain("Mona", page.Find("#project-roles").TextContent);
        Assert.Empty(Server.CallsTo<IProjectRoleService>(service => service.SetRoleAsync(default!, default)));
    }

    [Fact]
    public void A_refused_role_opens_its_box_with_the_words_typed_and_keeps_those_it_had()
    {
        Server.Refuse<IProjectRoleService>(service => service.SetRoleAsync(default!, default), Refusal.ProjectChangeNotAllowed);
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { Roles = [new ProjectRoleView(HUDA, "Design")] });
        IRenderedComponent<ProjectPage> page = Show();

        page.Rename("project-role-9", "Direction");

        Assert.Equal("Direction", page.Find("#project-role-9-name").GetAttribute("value"));
        Assert.Single(page.FindAll("#project-roles-card [role=alert]"));
        page.Find("#project-role-9-name").KeyDown("Escape");
        Assert.Equal("Design", page.Find("#project-role-9").TextContent.Trim());
    }

    [Fact]
    public void A_refused_new_role_opens_its_box_with_the_words_typed_which_can_be_sent_again()
    {
        Server.Answer<IProjectRoleService, IReadOnlyList<PersonSummary>>(service => service.GetRoleCandidatesAsync(0, default), new[] { MONA });
        Server.Refuse<IProjectRoleService>(service => service.SetRoleAsync(default!, default), Refusal.ProjectChangeNotAllowed);
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { Roles = [new ProjectRoleView(HUDA, "Design")] });
        IRenderedComponent<ProjectPage> page = Show();
        page.Pick("add-project-role", 0);

        page.EnterName("project-role-8-name", "Copy");

        Assert.Contains("Mona", page.Find("#project-roles").TextContent, StringComparison.Ordinal);
        Assert.Equal("Copy", page.Find("#project-role-8-name").GetAttribute("value"));
        page.EnterName("project-role-8-name", "Copy");
        Assert.Equal(["Copy", "Copy"], Server.Sent<IProjectRoleService, ProjectRoleForm>(service => service.SetRoleAsync(default!, default)).Select(form => form.Label));
    }

    [Fact]
    public void The_first_role_refused_later_opens_its_box_with_the_words_typed()
    {
        Server.Answer<IProjectRoleService, IReadOnlyList<PersonSummary>>(service => service.GetRoleCandidatesAsync(0, default), new[] { MONA });
        TaskCompletionSource<object?> giving = Server.Hold<IProjectRoleService>(service => service.SetRoleAsync(default!, default));
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { Roles = [] });
        IRenderedComponent<ProjectPage> page = Show();
        page.Pick("add-project-role", 0);
        page.EnterName("project-role-8-name", "Copy");
        Assert.Empty(page.FindAll("#project-role-8-name"));

        giving.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));

        page.WaitForAssertion(() => Assert.Equal("Copy", page.Find("#project-role-8-name").GetAttribute("value")));
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#project-roles-card [role=alert]")));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Key_resources_are_uploaded_linked_and_removed_on_the_project(string code)
    {
        UseLanguage(code);
        Shows(DefaultServerAnswers.LAUNCH_OVERVIEW with { KeyResources = [Resource()] });
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#key-resource-attach-file").Change(string.Empty);
        page.Find("#key-resource-attach-link-url").Change("https://drive.example/plan");
        page.Find("#key-resource-attach-link-form").Submit();
        page.Find("#remove-key-resources-4").Click();
        Assert.Empty(Server.CallsTo<IAttachmentService>(service => service.RemoveAsync(0, default)));
        page.Find("#remove-key-resources-4-confirm").Click();

        Assert.Equal(AttachmentRoutes.UploadPathOf(new AttachmentPlace { ProjectId = DefaultServerAnswers.LAUNCH }), Assert.Single(_files.Sent).Address);
        NewLinkForm link = Assert.Single(Server.Sent<IAttachmentService, NewLinkForm>(service => service.AddLinkAsync(default!, default)));
        Assert.Equal(DefaultServerAnswers.LAUNCH, link.Place.ProjectId);
        Assert.Equal([4], Server.Sent<IAttachmentService, long>(service => service.RemoveAsync(0, default)));
        AssertFitsAPhone(page);
    }

    private static AttachmentView Resource() => new(4, "brief.pdf", null, 2048, false, HUDA, DefaultServerAnswers.POSTED, true);

    private static string Unisolated(string text) => text.Replace("⁨", string.Empty).Replace("⁩", string.Empty).Trim();

    private void Shows(ProjectOverview overview) =>
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), overview);

    private IRenderedComponent<ProjectPage> Show()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));
        return Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
    }
}
