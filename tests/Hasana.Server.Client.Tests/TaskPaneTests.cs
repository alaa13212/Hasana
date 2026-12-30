using Hasana.Application.RichText;
using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Sections;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class TaskPaneTests : LocalisedContextBase
{
    private readonly StubChangeFeed _changes = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubBrowserElements _elements = new();

    public TaskPaneTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_changes);
        TemplateAnswers.LetWorkOnProjects(Server);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
    }

    [Theory]
    [InlineData("en", "Projects", "Fields", "Tags", "Followers", "Description", "Follow", "Add to project", "Attachments", "Subtasks", "Activity")]
    [InlineData("ar", "المشاريع", "الحقول", "الوسوم", "المتابعون", "الوصف", "متابعة", "إضافة إلى مشروع", "المرفقات", "المهام الفرعية", "النشاط")]
    public void The_pane_speaks_its_language_beyond_the_subtasks(string code, string projects, string fields, string tags, string followers, string description, string follow, string addToProject, string attachments, string subtasks, string activity)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(fields, pane.Find(".task-fields").GetAttribute("aria-label"));
        Assert.Equal([tags, followers, projects, description, subtasks, attachments, activity], pane.FindAll("#task-pane h3").Select(heading => heading.TextContent.Trim()).SkipWhile(heading => heading != tags));
        Assert.Equal(follow, pane.Find("#follow-task").TextContent.Trim());
        Assert.Equal(addToProject, pane.Find("#add-home").GetAttribute("aria-label"));
    }

    [Fact]
    public void The_subtasks_heading_counts_how_many_are_done()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal("1/2", pane.Find("#subtask-progress").TextContent.Trim());
    }

    [Fact]
    public void The_projects_a_task_lives_in_are_listed_with_their_sections_and_a_task_with_one_cannot_leave_it()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Homes = [new TaskHomeView(1, "Launch", 31, "Polish", true)] });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal("Launch", pane.Find("#task-homes .task-home-label").TextContent.Trim());
        Assert.Equal("/projects/1?task=21", pane.Find("#task-homes a").GetAttribute("href"));
        Assert.Equal("Polish", pane.Find($"#home-section-{DefaultServerAnswers.LAUNCH}").TextContent.Trim());
        Assert.Empty(pane.FindAll("#remove-home-1"));
    }

    [Theory]
    [InlineData("en", "In a private project you cannot open")]
    [InlineData("ar", "في مشروع خاص لا يمكنك فتحه")]
    public void An_owning_project_the_person_may_not_read_is_told_of_without_its_name_or_a_link(string code, string privateProject)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { ProjectId = 9, ProjectName = null, Homes = [new TaskHomeView(1, "Launch", null, null, false)] });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(privateProject, pane.Find("#task-private-project").TextContent.Trim());
        Assert.Empty(pane.FindAll("#task-private-project a"));
        Assert.Equal(["Launch"], pane.FindAll("#task-homes .task-home-label").Select(home => home.TextContent.Trim()));
    }

    [Fact]
    public void A_task_whose_only_project_the_person_may_not_read_says_that_alone()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { ProjectId = 9, ProjectName = null, Homes = [] });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(["In a private project you cannot open"], pane.FindAll("#task-projects-section p").Select(line => line.TextContent.Trim()));
    }

    [Fact]
    public void An_owning_project_the_person_may_read_says_nothing_of_a_private_project()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#task-private-project"));
    }

    [Fact]
    public void A_task_in_several_projects_can_leave_one_the_person_works_on()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Homes = [new TaskHomeView(1, "Launch", null, null, true), new TaskHomeView(2, "أفكار", null, null, false)] });
        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#remove-home-2"));
        pane.Find("#remove-home-1").Click();

        RemoveHomeForm sent = Assert.Single(Server.Sent<ITaskHomeService, RemoveHomeForm>(service => service.RemoveHomeAsync(default!, default)));
        Assert.Equal((21L, 1L), (sent.TaskId, sent.ProjectId));
    }

    [Theory]
    [InlineData("en", "from the parent task")]
    [InlineData("ar", "من المهمة الأم")]
    public void A_subtask_leaves_only_the_projects_it_was_added_to_itself(string code, string inherited)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SKELETON_TASK_DETAIL with { Homes = [new TaskHomeView(1, "Launch", null, null, true, true), new TaskHomeView(2, "Ideas", null, null, true)] });

        IRenderedComponent<TaskPane> pane = Show(41);

        Assert.Equal([true, false], pane.FindAll("#task-homes li").Select(home => home.TextContent.Contains(inherited, StringComparison.Ordinal)));
        Assert.Empty(pane.FindAll("#remove-home-1"));
        Assert.Single(pane.FindAll("#remove-home-2"));
    }

    [Fact]
    public void Adding_the_task_to_a_project_offers_the_other_projects_and_adds_the_one_picked()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(["Launch"], pane.OptionsOf("add-home"));
        pane.Pick("add-home", 0);

        AddHomeForm sent = Assert.Single(Server.Sent<ITaskHomeService, AddHomeForm>(service => service.AddHomeAsync(default!, default)));
        Assert.Equal((21L, (long?)DefaultServerAnswers.LAUNCH, (long?)null), (sent.TaskId, sent.ProjectId, sent.SectionId));
    }

    [Fact]
    public void A_project_of_a_team_whose_projects_the_person_does_not_work_on_is_not_offered()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Homes = [] });
        DefaultServerAnswers.AnswerRights(Server, team => team.Id == DefaultServerAnswers.CHARACTERS ? TemplateAnswers.WORKS_ON_PROJECTS : TeamRights.NONE);

        Assert.Equal(["Launch"], Show(21).OptionsOf("add-home"));
    }

    [Fact]
    public async Task A_project_the_task_is_added_to_shows_before_the_server_answers_and_goes_with_the_reason_when_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> answer = Server.Hold<ITaskHomeService>(service => service.AddHomeAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show(21);

        pane.Pick("add-home", 0);
        Assert.NotEmpty(pane.FindAll($"#task-home-{DefaultServerAnswers.LAUNCH}"));
        await pane.InvokeAsync(() => answer.SetException(new RefusedException(Refusal.UnknownProject)));

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll($"#task-home-{DefaultServerAnswers.LAUNCH}")));
        Assert.NotEmpty(pane.FindAll("#task-projects-section [role=alert]"));
    }

    [Fact]
    public void Someone_who_works_on_no_team_s_projects_cannot_add_the_task_to_one()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanAddToProject = false });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#add-home"));
    }

    [Fact]
    public void Each_custom_field_shows_its_value_in_an_input_of_its_kind()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal("Mind the hands", pane.Find("#field-1").GetAttribute("value"));
        Assert.Equal("number", pane.Find("#field-2").GetAttribute("type"));
        Assert.Equal("3.5", pane.Find("#field-2").GetAttribute("value"));
        Assert.Equal(["None", "Small", "Large"], pane.OptionsOf("field-3"));
        Assert.Equal(["Notes", "Story points", "Size"], pane.FindAll(".task-fields .label").Select(label => label.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("en", false)]
    [InlineData("ar", true)]
    [InlineData("ar", false)]
    public void Each_field_s_name_follows_the_direction_of_its_own_words(string code, bool canEdit)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = canEdit });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(["Notes", "Story points", "Size"], pane.FindAll(".task-fields .label > bdi[dir=auto]").Select(name => name.TextContent));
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
        pane.Pick("field-3", 1);
        pane.Find("#field-2").Change("");
        pane.Find("#field-form-2").Submit();

        IReadOnlyList<SetFieldValueForm> values = Server.Sent<ICustomFieldService, SetFieldValueForm>(service => service.SetFieldValueAsync(default!, default));
        Assert.Equal(
            [("Mind the feet", (decimal?)null, (long?)null), (string.Empty, 4m, null), (string.Empty, null, 10), (string.Empty, null, null)],
            values.Select(value => (value.Text, value.Number, value.OptionId)));
        Assert.Equal([1L, 2L, 3L, 2L], values.Select(value => value.FieldId));
    }

    [Theory]
    [InlineData("en", "15 Jan 2031", "24h 30m", "1h 30m", "Write hours and minutes, such as 1h 30m, 1.5h or 90m.")]
    [InlineData("ar", "15 يناير 2031", "24 س 30 د", "1 س 30 د", "اكتب الساعات والدقائق، مثل 1 س 30 د أو 1.5 س أو 90 د.")]
    public void A_date_is_picked_and_a_duration_typed_as_hours_and_minutes(string code, string day, string saved, string typed, string unreadable)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with
        {
            Fields =
            [
                new TaskFieldView(1, "Ship by", CustomFieldKind.Date, [], null, null, null, ProjectId: DefaultServerAnswers.IDEAS) { Date = new DateOnly(2031, 1, 15) },
                new TaskFieldView(2, "Effort", CustomFieldKind.Duration, [], null, null, null, ProjectId: DefaultServerAnswers.IDEAS) { Seconds = 88200 },
            ],
        });
        IRenderedComponent<TaskPane> pane = Show(21);
        Assert.Equal(day, pane.Find("#field-1").TextContent.Trim());
        Assert.Equal(saved, pane.Find("#field-2").GetAttribute("value"));

        pane.Find("#field-1").Click();
        pane.Find("[data-date='2031-01-20']").Click();
        pane.Find("#field-2").Change("2 days");
        pane.Find("#field-form-2").Submit();
        Assert.Contains(unreadable, pane.Find("#field-form-2").TextContent, StringComparison.Ordinal);
        pane.Find("#field-2").Change("1.5h");
        Assert.Equal(typed, pane.Find("#field-2").GetAttribute("value"));
        pane.Find("#field-form-2").Submit();
        pane.Find("#field-2").Change(string.Empty);
        pane.Find("#field-form-2").Submit();

        Assert.Equal([(1L, new DateOnly(2031, 1, 20), (int?)null), (2L, null, 5400), (2L, null, null)],
            Server.Sent<ICustomFieldService, SetFieldValueForm>(service => service.SetFieldValueAsync(default!, default)).Select(value => (value.FieldId, value.Date, value.Seconds)));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Each_project_of_a_task_lists_its_own_fields_under_it_and_folds_them_away()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with
            {
                Homes = [new TaskHomeView(DefaultServerAnswers.IDEAS, "Ideas", null, null, true), new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, true)],
                Fields =
                [
                    new TaskFieldView(1, "Size", CustomFieldKind.Text, [], null, null, null, "Ideas", DefaultServerAnswers.IDEAS),
                    new TaskFieldView(2, "Size", CustomFieldKind.Text, [], null, null, null, "Launch", DefaultServerAnswers.LAUNCH),
                ],
            });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(["field-1"], pane.FindAll($"#task-home-{DefaultServerAnswers.IDEAS} #task-fields-{DefaultServerAnswers.IDEAS} input").Select(input => input.Id));
        Assert.Equal(["field-2"], pane.FindAll($"#task-home-{DefaultServerAnswers.LAUNCH} #task-fields-{DefaultServerAnswers.LAUNCH} input").Select(input => input.Id));
        pane.Find($"#task-home-fold-{DefaultServerAnswers.IDEAS}").Click();

        Assert.Empty(pane.FindAll($"#task-fields-{DefaultServerAnswers.IDEAS}"));
        Assert.Equal("false", pane.Find($"#task-home-fold-{DefaultServerAnswers.IDEAS}").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Picking_a_section_beside_a_project_moves_the_task_there()
    {
        UseLanguage("en");
        AnswerWithSections(new SectionView(31, "Polish", []));
        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(["No section", "Polish"], pane.OptionsOf($"home-section-{DefaultServerAnswers.IDEAS}"));
        pane.Pick($"home-section-{DefaultServerAnswers.IDEAS}", 1);

        MoveTaskForm sent = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
        Assert.Equal((21L, DefaultServerAnswers.IDEAS, (long?)31), (sent.TaskId, sent.ProjectId, sent.SectionId));
    }

    [Fact]
    public void A_project_without_sections_offers_none_to_move_to()
    {
        UseLanguage("en");
        AnswerWithSections();

        Assert.Empty(Show(21).FindAll($"#home-section-{DefaultServerAnswers.IDEAS}"));
    }

    [Fact]
    public void The_pane_neither_creates_fields_nor_shows_a_field_section_for_a_task_without_any()
    {
        UseLanguage("en");

        Assert.Empty(Show(21).FindAll(".task-fields dialog, #new-field-form"));
        Assert.Empty(Show(22).FindAll(".task-fields"));
    }

    [Fact]
    public void The_pane_watches_the_field_lists_of_the_task_s_projects()
    {
        UseLanguage("en");
        StubChangeFeed changes = (StubChangeFeed)Services.GetRequiredService<IChangeFeed>();

        Show(21);

        Assert.Contains(new LiveItem(LiveItemKind.ProjectFields, DefaultServerAnswers.IDEAS), changes.Watching);
    }

    [Fact]
    public void Someone_who_cannot_change_the_task_reads_the_fields_without_inputs()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = false, CanAddToProject = false });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll(".task-fields input, .task-fields select"));
        Assert.Contains("Mind the hands", pane.Find(".task-fields").TextContent);
        Assert.Contains("Large", pane.Find(".task-fields").TextContent);
    }

    [Fact]
    public void Tags_show_as_chips_in_their_colour_that_come_off()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(["Urgent"], pane.FindAll("#task-tags .tag-chip").Select(chip => chip.TextContent.Trim()));
        Assert.Equal(((int)TagColour.Blue).ToString(), pane.Find("#task-tags .tag-chip").GetAttribute("data-tone"));
        pane.Find("#remove-tag-1").Click();

        Assert.Equal(1, Assert.Single(Server.Sent<ITagService, RemoveTagForm>(service => service.RemoveTagAsync(default!, default))).TagId);
    }

    [Theory]
    [InlineData("en", "Add tag", "Find or create a tag", "Create tag “Villain”")]
    [InlineData("ar", "إضافة وسم", "ابحث عن وسم أو أنشئه", "إنشاء الوسم «Villain»")]
    public void The_tags_are_offered_with_those_on_the_task_marked_and_a_new_name_offers_a_new_tag(string code, string add, string find, string create)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show(21, DefaultServerAnswers.LAUNCH);

        Assert.Equal(add, pane.Find("#add-tag-button").GetAttribute("aria-label"));
        pane.Find("#add-tag-button").Click();

        Assert.Equal(find, pane.Find("#add-tag-button-search").GetAttribute("placeholder"));
        Assert.Contains("Hero art", pane.FindAll("#add-tag-button-options [aria-selected=false]").Select(option => option.TextContent.Trim()));
        Assert.Equal(pane.FindAll("#task-tags > .tag-chip").Select(chip => chip.TextContent.Trim()).Order(), pane.FindAll("#add-tag-button-options [aria-selected=true]").Select(option => option.TextContent.Trim()).Order());
        pane.Find("#add-tag-button-search").Input("Villain");
        Assert.Equal(create, Flat(pane.Find("#add-tag-button-new").TextContent).Trim());
        TaskTagQuery query = Server.Sent<ITagService, TaskTagQuery>(service => service.GetTaskTagChoicesAsync(default!, default))[^1];
        Assert.Equal((21L, (long?)DefaultServerAnswers.LAUNCH), (query.TaskId, query.OpenedFromProjectId));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Several_tags_are_picked_in_one_go_and_Enter_makes_the_new_one_searched_for()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21, DefaultServerAnswers.LAUNCH);

        pane.Find("#add-tag-button").Click();
        pane.FindAll("#add-tag-button-options button").Single(option => option.TextContent.Contains("Hero art")).Click();
        pane.Find("#add-tag-button-search").Input("Villain");
        pane.Find("#add-tag-button-search").KeyDown("Enter");

        AddTagForm picked = Assert.Single(Server.Sent<ITagService, AddTagForm>(service => service.AddTagAsync(default!, default)));
        Assert.Equal((21L, 2L), (picked.TaskId, picked.TagId));
        NewTaskTagForm added = Assert.Single(Server.Sent<ITagService, NewTaskTagForm>(service => service.AddNewTagAsync(default!, default)));
        Assert.Equal((21L, (long?)DefaultServerAnswers.LAUNCH, "Villain"), (added.TaskId, added.OpenedFromProjectId, added.Name));
        Assert.NotEmpty(pane.FindAll("#add-tag-button-menu"));
    }

    [Fact]
    public void Add_new_is_left_out_without_a_project_to_add_to_and_the_picker_without_anything_to_offer()
    {
        UseLanguage("en");
        Server.Answer<ITagService, TaskTagChoices>(service => service.GetTaskTagChoicesAsync(default!, default),
            DefaultServerAnswers.TAG_CHOICES with { NewTagProject = null });
        IRenderedComponent<TaskPane> pane = Show(21);

        pane.SearchFor("add-tag-button", "Villain");

        Assert.Empty(pane.FindAll("#add-tag-button-new"));
        Server.Answer<ITagService, TaskTagChoices>(service => service.GetTaskTagChoicesAsync(default!, default),
            new TaskTagChoices([], null));
        Assert.Empty(Show(21).FindAll("#add-tag-button"));
    }

    [Fact]
    public void A_person_who_cannot_change_the_task_is_offered_no_tags()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = false, CanAddToProject = false });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Empty(pane.FindAll("#add-tag-button, #remove-tag-1"));
        Assert.Empty(Server.CallsTo<ITagService>(service => service.GetTaskTagChoicesAsync(default!, default)));
    }

    [Fact]
    public async Task A_change_to_the_tags_of_a_project_of_the_task_reloads_the_pane()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Tags = [new TagSummary(1, "Now", TagColour.Red)] });

        await pane.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(new LiveItem(LiveItemKind.ProjectTags, DefaultServerAnswers.IDEAS)));

        Assert.Equal("Now", pane.Find("#task-tags .tag-chip").TextContent.Trim());
    }

    [Fact]
    public void Followers_are_listed_and_the_button_follows_and_then_unfollows_for_the_caller()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        pane.Find("#task-followers-button").Click();
        Assert.Equal(["Huda Karim"], pane.FindAll("#task-followers .list-row").Select(row => row.TextContent.Trim()));

        pane.Find("#follow-task").Click();
        Assert.Equal([21L], Server.Sent<IFollowerService, long>(service => service.FollowTaskAsync(0, default)));

        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { IsFollowing = true });
        pane = Show(21);
        pane.Find("#follow-task").Click();
        Assert.Equal([21L], Server.Sent<IFollowerService, long>(service => service.UnfollowTaskAsync(0, default)));
        Assert.Equal("Unfollow", pane.Find("#follow-task").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "No followers yet.")]
    [InlineData("ar", "لا متابعين بعد.")]
    public void Someone_who_may_not_follow_the_task_is_not_offered_it_but_may_stop(string code, string nobody)
    {
        UseLanguage(code);
        TaskDetail readFromBelow = DefaultServerAnswers.SETUP_TASK_DETAIL with { CanFollow = false };
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), readFromBelow);
        IRenderedComponent<TaskPane> pane = Show(21);
        Assert.Empty(pane.FindAll("#follow-task"));
        Assert.Single(pane.FindAll("#task-followers-button"));

        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), readFromBelow with { Followers = [] });
        Assert.Contains(nobody, Show(21).Find("#task-followers-section").TextContent);

        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), readFromBelow with { IsFollowing = true });
        Assert.Single(Show(21).FindAll("#follow-task"));
    }

    [Fact]
    public void A_refused_change_says_why_in_the_section_it_was_made_in()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        Server.Refuse<ICustomFieldService>(service => service.SetFieldValueAsync(default!, default), Refusal.InvalidFieldValue);

        pane.Find("#field-1").Change("x");
        pane.Find("#field-form-1").Submit();

        Assert.Equal("This value does not fit the field.", pane.Find(".task-fields [role=alert]").TextContent.Trim());
    }

    [Fact]
    public async Task An_assignee_shows_before_the_server_answers_and_the_one_before_is_back_with_the_reason_when_refused()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [DefaultServerAnswers.OMAR]);
        TaskCompletionSource<AssignmentChangeResult> answer = Server.HoldNext<ITaskService, AssignmentChangeResult>(service => service.AssignTaskAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show(21);
        string before = pane.Find("#task-assignee").TextContent.Trim();

        pane.Find("#task-assignee").Click();
        pane.FindAll("#task-assignee-options button").Single(option => option.TextContent.Contains(DefaultServerAnswers.OMAR.Name)).Click();
        Assert.Contains(DefaultServerAnswers.OMAR.Name, pane.Find("#task-assignee").TextContent);

        await pane.InvokeAsync(() => answer.SetException(new RefusedException(Refusal.UnknownPerson)));

        pane.WaitForAssertion(() => Assert.Equal(before, pane.Find("#task-assignee").TextContent.Trim()));
        Assert.NotEmpty(pane.FindAll(".task-pane-body [role=alert]"));
    }

    [Fact]
    public void Taking_the_last_tag_off_in_the_open_list_keeps_the_list_open()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21, DefaultServerAnswers.LAUNCH);
        Server.Hold<ITagService>(service => service.RemoveTagAsync(default!, default));

        pane.Find("#add-tag-button").Click();
        pane.Find("#add-tag-button-options [aria-selected=true] button").Click();

        Assert.Empty(pane.FindAll("#task-tags > .tag-chip"));
        Assert.NotEmpty(pane.FindAll("#add-tag-button-menu"));
    }

    [Fact]
    public async Task A_tag_shows_before_the_server_answers_and_goes_when_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> answer = Server.Hold<ITagService>(service => service.AddNewTagAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show(21, DefaultServerAnswers.LAUNCH);

        pane.SearchFor("add-tag-button", "Villain");
        pane.Find("#add-tag-button-new").Click();
        Assert.Contains("Villain", pane.Find("#task-tags").TextContent);

        await pane.InvokeAsync(() => answer.SetException(new RefusedException(Refusal.UnknownTag)));

        pane.WaitForAssertion(() => Assert.DoesNotContain("Villain", pane.Find("#task-tags").TextContent));
        Assert.NotEmpty(pane.FindAll("#task-tags-section [role=alert]"));
    }

    [Fact]
    public void A_refused_tag_says_why_beside_the_tags()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        Server.Refuse<ITagService>(service => service.AddTagAsync(default!, default), Refusal.UnknownTag);

        pane.Find("#add-tag-button").Click();
        pane.FindAll("#add-tag-button-options button").Single(option => option.TextContent.Contains("Hero art")).Click();

        Assert.Equal("This tag is no longer offered. Reload the page.", pane.Find("#task-tags-section [role=alert]").TextContent.Trim());
    }

    [Fact]
    public void A_person_who_reads_a_task_through_the_project_the_pane_was_opened_from_mentions_that_projects_tasks_first_though_its_owning_project_refuses_them()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { ProjectId = 9, ProjectName = null });

        IRenderedComponent<TaskPane> pane = Show(21, DefaultServerAnswers.LAUNCH);

        Assert.Equal(DefaultServerAnswers.LAUNCH, pane.FindComponent<CommentComposer>().Instance.ProjectId);
    }

    [Fact]
    public void A_person_who_reads_a_task_only_through_a_home_mentions_that_homes_tasks_first_when_the_pane_was_not_opened_from_a_project()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { ProjectId = 9, ProjectName = null, Homes = [new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, false)] });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(DefaultServerAnswers.LAUNCH, pane.FindComponent<CommentComposer>().Instance.ProjectId);
    }

    [Fact]
    public void The_pane_with_every_section_fits_a_phone()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Show(21);

        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", false, "Huda Karim is not in Engineering. Add them to the team or assign this task to someone else.")]
    [InlineData("ar", false, "ليس Huda Karim في فريق Engineering. أضفه إلى الفريق أو أسند هذه المهمة إلى شخص آخر.")]
    [InlineData("en", true, "Huda Karim is not in Engineering. Assign this task to someone else.")]
    [InlineData("ar", true, "ليس Huda Karim في فريق Engineering. أسند هذه المهمة إلى شخص آخر.")]
    public void A_task_to_reassign_says_who_is_not_in_which_team_and_offers_the_assignee_picker(string code, bool isDeactivated, string warning)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Assignee = new PersonSummary(7, "Huda Karim", "huda@alnoor.example"), AssigneeTeam = new AssigneeTeam(5, "Engineering"), IsToReassign = true, IsAssigneeDeactivated = isDeactivated });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(warning, string.Join(' ', pane.Find("#task-reassign").TextContent.Split(default(char[]), StringSplitOptions.RemoveEmptyEntries)));
        Assert.NotEmpty(pane.OptionsOf("task-assignee"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Huda Karim is not in Engineering.")]
    [InlineData("ar", "ليس Huda Karim في فريق Engineering.")]
    public void A_reader_who_may_not_assign_is_told_only_who_is_not_in_the_team(string code, string fact)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Assignee = new PersonSummary(7, "Huda Karim", "huda@alnoor.example"), AssigneeTeam = new AssigneeTeam(5, "Engineering"), IsToReassign = true, CanAssign = false });

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.Equal(fact, pane.Find("#task-reassign").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Edit description")]
    [InlineData("ar", "تعديل الوصف")]
    public async Task The_description_reads_as_text_until_it_is_opened_and_leaving_it_unchanged_sends_nothing(string code, string edit)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show(21);
        Assert.Contains("<strong>hero</strong>", pane.Find("#task-description-text").InnerHtml);
        Assert.Empty(pane.FindAll("#task-description"));
        Assert.Equal(edit, pane.Find("#edit-description").GetAttribute("aria-label"));
        Assert.Equal("edit-description", pane.Find("#task-description-section").GetAttribute("data-edit-by"));

        await pane.EditDescriptionAsync();
        await pane.LeaveTextAsync(_textArea, "task-description");

        Assert.Empty(Server.CallsTo<ITaskService>(service => service.DescribeTaskAsync(default!, default)));
        Assert.Empty(pane.FindAll("#task-description"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task Leaving_the_description_goes_back_to_reading_what_was_kept()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default), new SavedDescription("Rig the villain", "<p>Rig the villain</p>", 1));
        IRenderedComponent<TaskPane> pane = Show(21);
        await pane.EditDescriptionAsync();
        Assert.Equal("task-description", _elements.Focused[^1]);
        pane.Find("#task-description").Input("Rig the villain");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Description = "Rig the villain", DescriptionVersion = 1, DescriptionHtml = "<p>Rig the villain</p>" });

        await pane.LeaveTextAsync(_textArea, "task-description");

        Assert.Single(Server.CallsTo<ITaskService>(service => service.DescribeTaskAsync(default!, default)));
        Assert.Empty(pane.FindAll("#task-description"));
        Assert.Equal("Rig the villain", pane.Find("#task-description-text").TextContent.Trim());
        Assert.Equal("edit-description", _elements.Focused[^1]);
    }

    [Fact]
    public void Someone_who_may_only_read_is_offered_no_way_to_edit_the_description_or_add_properties()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.BARE_TASK_DETAIL with { CanEdit = false });

        IRenderedComponent<TaskPane> pane = Show(1);

        Assert.Empty(pane.FindAll("#edit-description, #task-addable, #assign-to-me"));
    }

    [Fact]
    public void Someone_who_may_only_read_sees_a_description_that_is_written_and_no_section_that_holds_nothing()
    {
        UseLanguage("en");
        TaskDetail bare = DefaultServerAnswers.BARE_TASK_DETAIL with { CanEdit = false, DescriptionHtml = string.Empty };
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), bare);
        Assert.Empty(Show(1).FindAll("#task-description-section, #subtasks-section"));

        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), bare with { DescriptionHtml = "<p>Rig the hero</p>" });
        Assert.Null(Show(1).Find("#task-description-section").GetAttribute("data-edit-by"));
    }

    [Theory]
    [InlineData("en", "Assign to me", "هدى الحربي (you)")]
    [InlineData("ar", "أسندها إليّ", "هدى الحربي (أنت)")]
    public void A_task_of_nobody_is_taken_in_one_press_and_the_person_leads_the_people(string code, string take, string own)
    {
        UseLanguage(code);
        PersonSummary me = new(DefaultServerAnswers.ADMIN.Id, DefaultServerAnswers.ADMIN.Name, "huda@alnoor.example");
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [DefaultServerAnswers.OMAR, me]);
        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21).AddCascadingValue(DefaultServerAnswers.ADMIN)));
        Assert.Equal([own, "Omar Salem"], pane.OptionsOf("task-assignee").Skip(1));

        Assert.Equal(take, pane.Find("#assign-to-me").TextContent.Trim());
        pane.Find("#assign-to-me").Click();

        Assert.Equal(me.Id, Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default))).PersonId);
    }

    [Fact]
    public async Task A_description_nobody_is_typing_in_follows_what_others_save()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        await pane.EditDescriptionAsync();

        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Description = "Rig the villain", DescriptionVersion = 1, DescriptionHtml = "<p>Rig the villain</p>" });
        await ChangeElsewhereAsync(pane, 21);

        Assert.Equal("Rig the villain", pane.Find("#task-description").GetAttribute("value"));
    }

    [Fact]
    public async Task The_editor_comes_and_goes_with_the_right_to_change_the_task()
    {
        UseLanguage("en");
        TaskDetail reading = DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = false, Description = string.Empty };
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), reading);
        IRenderedComponent<TaskPane> pane = Show(21);
        Assert.Empty(pane.FindAll("#task-description"));
        Assert.NotEmpty(pane.FindAll(".task-description"));

        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            reading with { CanEdit = true, Description = "Rig it", DescriptionVersion = 1 });
        await ChangeElsewhereAsync(pane, 21);
        await pane.EditDescriptionAsync();
        Assert.Equal("Rig it", pane.Find("#task-description").GetAttribute("value"));

        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), reading);
        await ChangeElsewhereAsync(pane, 21);
        Assert.Empty(pane.FindAll("#task-description, #edit-description"));
    }

    [Fact]
    public async Task Renaming_after_someone_else_changed_the_description_sends_the_name_alone()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show(21);
        await pane.EditDescriptionAsync();
        pane.Find("#task-description").Input("Rig the sidekick");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Description = "Rig the villain", DescriptionVersion = 1, DescriptionHtml = "<p>Rig the villain</p>" });
        await ChangeElsewhereAsync(pane, 21);

        await pane.InvokeAsync(() => pane.Find("#task-name").Change("Rig the villain"));
        await pane.InvokeAsync(() => pane.Find("#task-name-form").Submit());

        pane.WaitForAssertion(() => Assert.Equal("Rig the villain", Assert.Single(Server.Sent<ITaskService, TaskRenameForm>(service => service.RenameTaskAsync(default!, default))).Name));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.DescribeTaskAsync(default!, default)));
        Assert.Equal("Rig the sidekick", pane.Find("#task-description").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "This task does not exist.")]
    [InlineData("ar", "هذه المهمة غير موجودة.")]
    public async Task Losing_sight_of_a_task_while_writing_in_it_shows_not_found_and_clears_everything_including_unsaved_text(string code, string notFound)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = await ShowWithUnsavedTextAsync();
        Server.Refuse<ITaskService>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);

        await ChangeElsewhereAsync(pane, 21);

        AssertNotFoundAndCleared(pane, notFound);
    }

    [Theory]
    [InlineData(true, "en", "This task does not exist.")]
    [InlineData(false, "en", "This task does not exist.")]
    [InlineData(true, "ar", "هذه المهمة غير موجودة.")]
    [InlineData(false, "ar", "هذه المهمة غير موجودة.")]
    public async Task Losing_sight_mid_fetch_when_assignable_or_destinations_refuse_shows_not_found_and_clears_state(bool shouldRefuseAssignable, string code, string notFound)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = await ShowWithUnsavedTextAsync();
        if (shouldRefuseAssignable)
            Server.Refuse<ITaskService>(service => service.GetAssignableAsync(0, default), Refusal.UnknownTask);
        else
            Server.Refuse<ITaskService>(service => service.GetDestinationsAsync(0, default), Refusal.UnknownTask);

        await ChangeElsewhereAsync(pane, 21);

        AssertNotFoundAndCleared(pane, notFound);
    }

    [Theory]
    [InlineData("en", "This task does not exist.")]
    [InlineData("ar", "هذه المهمة غير موجودة.")]
    public async Task Losing_sight_when_review_options_refuse_does_not_throw_and_shows_not_found_once_task_is_gone(string code, string notFound)
    {
        UseLanguage(code);
        DateTimeOffset asked = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        PersonSummary sara = DefaultServerAnswers.SARA;
        ReviewRoundView reviewRound = new(1, sara, asked, [], [], 1);
        DeliverableView deliverable = new(5, string.Empty, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [], [sara], [reviewRound]);
        DecisionRoundView decisionRound = new(1, sara, sara, "Ship?", string.Empty, new(new DateOnly(2026, 12, 3), 2), [], asked, null, string.Empty);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with
            {
                Review = new WorkReviewView(ReviewOutcome.Pending, false, [deliverable], CanChange: true),
                DecisionRequests = [new DecisionRequestView(7, 1, false, true, false, false, [decisionRound], true)],
            });
        Server.Refuse<IReviewService>(service => service.GetRequestOptionsAsync(0, default), Refusal.UnknownTask);

        IRenderedComponent<TaskPane> pane = Show(21);

        Assert.NotEmpty(pane.FindAll("#task-review, #task-decisions, #request-approval-open"));

        Server.Refuse<ITaskService>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);
        await ChangeElsewhereAsync(pane, 21);

        Assert.Equal(notFound, pane.Find(".task-pane-body p").TextContent.Trim());
        Assert.Empty(pane.FindAll("#task-name-form, #task-description, .task-pane-title"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task A_pane_whose_task_is_gone_closes_without_asking_about_the_words_lost_with_it()
    {
        bool isClosed = false;
        Server.Refuse<ITaskService>(service => service.DescribeTaskAsync(default!, default), Refusal.UnknownTask);
        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters
            .Add(component => component.TaskId, 21)
            .Add(component => component.OnClose, () => isClosed = true)));
        await pane.EditDescriptionAsync();
        pane.Find("#task-description").Input("Unsaved description");
        Server.Refuse<ITaskService>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);
        await ChangeElsewhereAsync(pane, 21);
        Assert.Empty(pane.FindAll("#task-description"));

        await pane.Find($"#{TaskPane.CLOSE_ID}").ClickAsync();

        Assert.True(isClosed);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public void Assigning_a_task_out_of_sight_closes_the_pane()
    {
        UseLanguage("en");
        bool isClosed = false;
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters
            .Add(component => component.TaskId, 21)
            .Add(component => component.OnClose, () => isClosed = true));
        Server.Refuse<ITaskService>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);

        pane.Pick("task-assignee", 1);

        Assert.True(isClosed);
    }

    private Task ChangeElsewhereAsync(IRenderedComponent<TaskPane> pane, long taskId) =>
        pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, taskId)));

    /// <summary>Opens task 21 and writes a name and a description that are not saved yet.</summary>
    private async Task<IRenderedComponent<TaskPane>> ShowWithUnsavedTextAsync()
    {
        IRenderedComponent<TaskPane> pane = Show(21);
        pane.Find("#task-name").Change("Unsaved title");
        await pane.EditDescriptionAsync();
        pane.Find("#task-description").Input("Unsaved description");
        return pane;
    }

    /// <summary>Checks that the pane says the task is gone and shows nothing of it, the unsaved text included.</summary>
    private static void AssertNotFoundAndCleared(IRenderedComponent<TaskPane> pane, string notFound)
    {
        Assert.Equal(notFound, pane.Find(".task-pane-body p").TextContent.Trim());
        Assert.Empty(pane.FindAll("#task-name-form, #task-description, .task-pane-title"));
        Assert.DoesNotContain("Unsaved title", pane.Markup);
        Assert.DoesNotContain("Unsaved description", pane.Markup);
        AssertFitsAPhone(pane);
    }

    /// <summary>Has the task's project hold <paramref name="sections" />.</summary>
    private void AnswerWithSections(params SectionView[] sections) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
        DefaultServerAnswers.SETUP_TASK_DETAIL with { Homes = [DefaultServerAnswers.SETUP_TASK_DETAIL.Homes[0] with { Sections = sections }] });

    private IRenderedComponent<TaskPane> Show(long taskId) =>
        WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, taskId)));

    private IRenderedComponent<TaskPane> Show(long taskId, long projectId) =>
        WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, taskId).Add(pane => pane.ProjectId, projectId)));
}
