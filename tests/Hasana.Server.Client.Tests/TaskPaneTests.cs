using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TaskPaneTests : LocalisedContextBase
{
    private readonly StubProjectService _projects = new();
    private readonly StubTaskService _tasks = new();
    private readonly StubTaskHomeService _homes = new();
    private readonly StubCustomFieldService _fields = new();
    private readonly StubTagService _tags = new();
    private readonly StubFollowerService _followers = new();

    public TaskPaneTests()
    {
        Services.AddSingleton<IProjectService>(_projects);
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<ITaskHomeService>(_homes);
        Services.AddSingleton<ICustomFieldService>(_fields);
        Services.AddSingleton<ITagService>(_tags);
        Services.AddSingleton<IFollowerService>(_followers);
        Services.AddSingleton<ICommentService>(new StubCommentService());
        Services.AddSingleton<ITaskActivityService>(new StubTaskActivityService());
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Projects", "Fields", "Tags", "Followers", "Follow", "Add to project", "Subtasks", "Activity")]
    [InlineData("ar", "المشاريع", "الحقول", "الوسوم", "المتابعون", "متابعة", "إضافة إلى مشروع", "المهام الفرعية", "النشاط")]
    public void The_pane_speaks_its_language_beyond_the_subtasks(string code, string projects, string fields, string tags, string followers, string follow, string addToProject, string subtasks, string activity)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal([projects, fields, tags, followers, subtasks, activity], pane.FindAll("#task-pane h3").Skip(2).Select(heading => heading.TextContent.Trim()));
        Assert.Equal(follow, pane.Find("#follow-task").TextContent.Trim());
        Assert.Equal(addToProject, pane.Find("#add-home-form button[type=submit]").TextContent);
    }

    [Fact]
    public void The_projects_a_task_lives_in_are_listed_with_their_sections_and_a_task_with_one_cannot_leave_it()
    {
        UseLanguage("en");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { Homes = [new TaskHomeView(1, "Launch", 31, "Polish", true)] };

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal("Launch", pane.Find("#task-homes a").TextContent.Trim());
        Assert.Equal("/projects/1?task=21", pane.Find("#task-homes a").GetAttribute("href"));
        Assert.Contains("in Polish", pane.Find("#task-homes").TextContent);
        Assert.Empty(pane.FindAll("#remove-home-1"));
    }

    [Theory]
    [InlineData("en", "Private project")]
    [InlineData("ar", "مشروع خاص")]
    public void An_owning_project_the_person_may_not_read_shows_as_a_private_project_link_without_its_name(string code, string privateProject)
    {
        UseLanguage(code);
        _tasks.Tasks[21] = _tasks.Tasks[21] with { ProjectId = 9, ProjectName = null, Homes = [new TaskHomeView(1, "Launch", null, null, false)] };

        IRenderedComponent<TaskPane> pane = Show(21);

        IElement link = pane.Find("#task-private-project a");
        Assert.Equal(privateProject, link.TextContent.Trim());
        Assert.Equal("/projects/9", link.GetAttribute("href"));
        Assert.Equal(["Launch"], pane.FindAll("#task-homes a").Select(home => home.TextContent.Trim()));
    }

    [Fact]
    public void An_owning_project_the_person_may_read_shows_no_private_project_link()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#task-private-project"));
    }

    [Fact]
    public void A_task_in_several_projects_can_leave_one_the_person_works_on()
    {
        UseLanguage("en");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { Homes = [new TaskHomeView(1, "Launch", null, null, true), new TaskHomeView(2, "أفكار", null, null, false)] };
        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#remove-home-2"));
        pane.Find("#remove-home-1").Click();

        RemoveHomeForm sent = Assert.Single(_homes.Removed);
        Assert.Equal((21L, 1L), (sent.TaskId, sent.ProjectId));
    }

    [Fact]
    public void Adding_the_task_to_a_project_offers_the_other_projects_and_their_sections()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(["Choose a project", "Launch"], pane.FindAll("#add-home-project option").Select(option => option.TextContent));
        pane.Find("#add-home-project").Change("1");
        Assert.Equal(["No section", "Polish"], pane.FindAll("#add-home-section option").Select(option => option.TextContent));
        pane.Find("#add-home-section").Change("1");
        pane.Find("#add-home-form").Submit();

        AddHomeForm sent = Assert.Single(_homes.Added);
        Assert.Equal((21L, (long?)1, (long?)StubProjectService.SECTION), (sent.TaskId, sent.ProjectId, sent.SectionId));
    }

    [Fact]
    public void Adding_to_a_project_without_picking_one_is_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        pane.Find("#add-home-form").Submit();

        Assert.Empty(_homes.Added);
    }

    [Fact]
    public void Someone_who_works_on_no_team_s_projects_cannot_add_the_task_to_one()
    {
        UseLanguage("en");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { CanAddToProject = false };

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#add-home-form"));
    }

    [Fact]
    public void Each_custom_field_shows_its_value_in_an_input_of_its_kind()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal("Mind the hands", pane.Find("#field-1").GetAttribute("value"));
        Assert.Equal("number", pane.Find("#field-2").GetAttribute("type"));
        Assert.Equal("3.5", pane.Find("#field-2").GetAttribute("value"));
        Assert.Equal(["None", "Small", "Large"], pane.FindAll("#field-3 option").Select(option => option.TextContent));
        Assert.Equal(["Notes", "Story points", "Size"], pane.FindAll("#task-fields .label").Where(label => label.Closest("#new-field-form") is null).Select(label => label.TextContent.Trim()));
    }

    [Fact]
    public void Changing_a_field_sends_the_value_of_its_kind_and_emptying_it_clears_it()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        pane.Find("#field-1").Change("Mind the feet");
        pane.Find("#field-form-1").Submit();
        pane.Find("#field-2").Change("4");
        pane.Find("#field-form-2").Submit();
        pane.Find("#field-3").Change("1");
        pane.Find("#field-2").Change("");
        pane.Find("#field-form-2").Submit();

        Assert.Equal(
            [("Mind the feet", (decimal?)null, (long?)null), (string.Empty, 4m, null), (string.Empty, null, 10), (string.Empty, null, null)],
            _fields.Values.Select(value => (value.Text, value.Number, value.OptionId)));
        Assert.Equal([1L, 2L, 3L, 2L], _fields.Values.Select(value => value.FieldId));
    }

    [Fact]
    public void A_field_is_created_with_a_name_a_kind_and_for_a_dropdown_its_options()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        pane.Find("#new-field-name").Change("Risk");
        pane.Find("#new-field-kind").Change(((int)CustomFieldKind.Dropdown).ToString());
        pane.Find("#new-field-options-add").Click();
        pane.Find("#new-field-options-0").Change("High");
        pane.Find("#new-field-form").Submit();

        NewCustomFieldForm sent = Assert.Single(_fields.Created);
        Assert.Equal(("Risk", CustomFieldKind.Dropdown), (sent.Name, sent.Kind));
        Assert.Equal(["High"], sent.OptionNames);
    }

    [Fact]
    public void Only_a_dropdown_asks_for_options_and_a_field_without_a_name_is_not_sent()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#new-field-options-add"));
        pane.Find("#new-field-form").Submit();

        Assert.Empty(_fields.Created);
    }

    [Fact]
    public void Someone_who_works_on_no_team_s_projects_cannot_create_a_field()
    {
        UseLanguage("en");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { CanAddToProject = false };

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#new-field-form"));
    }

    [Fact]
    public void Someone_who_cannot_change_the_task_reads_the_fields_without_inputs()
    {
        UseLanguage("en");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { CanEdit = false, CanAddToProject = false };

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#task-fields input, #task-fields select"));
        Assert.Contains("Mind the hands", pane.Find("#task-fields").TextContent);
        Assert.Contains("Large", pane.Find("#task-fields").TextContent);
    }

    [Fact]
    public void Tags_show_as_chips_that_come_off_and_a_tag_is_added_by_name_with_the_workspace_tags_as_suggestions()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(["Urgent"], pane.FindAll("#task-tags .badge").Select(chip => chip.TextContent.Trim()));
        Assert.Equal(["Urgent", "Hero art"], pane.FindAll("#new-tag-suggestions option").Select(option => option.GetAttribute("value")));
        pane.Find("#remove-tag-1").Click();
        pane.Find("#new-tag").Change("Hero art");
        pane.Find("#add-tag-form").Submit();

        Assert.Equal(1, Assert.Single(_tags.Removed).TagId);
        AddTagForm added = Assert.Single(_tags.Added);
        Assert.Equal((21L, "Hero art"), (added.TaskId, added.Name));
    }

    [Fact]
    public void A_tag_name_left_blank_is_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        pane.Find("#add-tag-form").Submit();

        Assert.Empty(_tags.Added);
        Assert.Equal("Enter the tag's name, up to 200 characters.", pane.Find("#new-tag-refusal").TextContent);
    }

    [Fact]
    public void Followers_are_listed_and_the_button_follows_and_then_unfollows_for_the_caller()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        Assert.Equal(["Huda Karim"], pane.FindAll("#task-followers .list-row").Select(row => row.TextContent.Trim()));

        pane.Find("#follow-task").Click();
        Assert.Equal([21L], _followers.Follows);

        _tasks.Tasks[21] = _tasks.Tasks[21] with { IsFollowing = true };
        pane = Show(21);
        pane.Find("#follow-task").Click();
        Assert.Equal([21L], _followers.Unfollows);
        Assert.Equal("Unfollow", pane.Find("#follow-task").TextContent.Trim());
    }

    [Fact]
    public void A_refused_change_says_why_in_the_section_it_was_made_in()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        _fields.Refusal = Refusal.InvalidFieldValue;

        pane.Find("#field-1").Change("x");
        pane.Find("#field-form-1").Submit();

        Assert.Equal("This value does not fit the field.", pane.Find("#field-form-1 [role=alert]").TextContent.Trim());
    }

    [Fact]
    public void A_refused_tag_says_why_beside_the_tags()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        _tags.Refusal = Refusal.MissingTagName;

        pane.Find("#new-tag").Change("x");
        pane.Find("#add-tag-form").Submit();

        Assert.Equal("Enter the tag's name, up to 200 characters.", pane.Find("#task-tags-section [role=alert]").TextContent.Trim());
    }

    [Fact]
    public void A_person_who_reads_a_task_through_the_project_the_pane_was_opened_from_mentions_that_projects_tasks_though_its_owning_project_refuses_them()
    {
        UseLanguage("en");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { ProjectId = 9, ProjectName = null };

        IRenderedComponent<TaskPane> pane = Show(21, StubProjectService.LAUNCH);

        pane.Find("#mention-open").Click();
        pane.Find("#mention-kind").Change("3");
        Assert.Equal(["Set up the rig", "Review shots"], pane.FindAll("#mention-target option").Select(option => option.TextContent));
        Assert.DoesNotContain("role=\"alert\"", pane.Find(".task-pane-foot").InnerHtml);
    }

    [Fact]
    public void A_person_who_reads_a_task_only_through_a_home_mentions_that_homes_tasks_when_the_pane_was_not_opened_from_a_project()
    {
        UseLanguage("en");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { ProjectId = 9, ProjectName = null, Homes = [new TaskHomeView(StubProjectService.LAUNCH, "Launch", null, null, false)] };

        IRenderedComponent<TaskPane> pane = Show(21);

        pane.Find("#mention-open").Click();
        pane.Find("#mention-kind").Change("3");
        Assert.Equal(["Set up the rig", "Review shots"], pane.FindAll("#mention-target option").Select(option => option.TextContent));
    }

    [Fact]
    public void The_pane_with_every_section_fits_a_phone()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Show(21);

        AssertFitsAPhone(pane);
    }

    private IRenderedComponent<TaskPane> Show(long taskId) =>
        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, taskId));

    private IRenderedComponent<TaskPane> Show(long taskId, long projectId) =>
        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, taskId).Add(pane => pane.ProjectId, projectId));
}
