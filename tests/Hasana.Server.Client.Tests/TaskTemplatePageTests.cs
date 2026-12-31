using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Changes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TaskTemplatePageTests : LocalisedContextBase
{
    private static readonly SignedInPerson YUSUF = new(70, "Yusuf", false, true);

    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserDragging _dragging = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubChangeFeed _changes = new();
    private TaskTemplateDetail _template = TaskTemplateAnswers.Trailer();

    public TaskTemplatePageTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<ITaskTemplateService, TaskTemplateDetail>(service => service.GetTemplateAsync(0, default), () => _template);
        Server.Answer<ITaskTemplateService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneeChoicesAsync(default), TaskTemplateAnswers.TEAMS);
        Server.Answer<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default));
        Server.Answer<ITaskTemplateService>(service => service.DeleteTemplateAsync(0, default));
    }

    [Theory]
    [InlineData("en", "Changed by Sara,", "Whoever uses the template", "Due after 1 working day", "Art (team)", "Due the same day", "Tasks already made from it stay as they are.")]
    [InlineData("ar", "آخر تعديل بواسطة Sara،", "من يستخدم القالب", "تُستحق بعد يوم عمل واحد", "Art (فريق)", "تُستحق في اليوم نفسه", "تبقى المهام المُنشأة منه كما هي.")]
    public void The_editor_speaks_its_language(string code, string change, string user, string first, string team, string second, string hint)
    {
        UseLanguage(code);

        IRenderedComponent<TaskTemplatePage> page = Show();

        Assert.Equal("مقطع دعائي", page.Find("h1 bdi").TextContent);
        Assert.StartsWith(change, page.Find("#last-change").TextContent, StringComparison.Ordinal);
        Assert.Equal(user, page.Find("#template-task-assignee bdi").TextContent);
        Assert.Equal(["هدى الحربي", first, team, second, "Omar Haddad"], page.FindAll(".template-task-facts > span").Select(fact => Plain(fact.TextContent).Trim()));
        Assert.Equal(hint, page.Find(".template-save p").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Omar Haddad left this team or is deactivated, so the task goes to the team's Intake.")]
    [InlineData("ar", "لم يعد Omar Haddad ضمن هذا الفريق أو عُطّل حسابه، لذا تذهب المهمة إلى طلبات الفريق.")]
    public void Someone_who_left_the_team_is_marked(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.Equal("Omar Haddad", page.Find(".is-gone bdi").TextContent);

        page.Find("#template-subtask-3-details").Click();

        Assert.Equal(words, page.Find("#template-subtask-3-gone").TextContent);
    }

    [Theory]
    [InlineData("en", "Art is retired, so the task goes to nobody until you choose someone else.")]
    [InlineData("ar", "الفريق Art موقوف، لذا لا تُسند المهمة إلى أحد حتى تختار غيره.")]
    public void A_retired_team_is_marked_and_said_to_get_nothing(string code, string words)
    {
        UseLanguage(code);
        _template = _template with { Tasks = _template.Tasks.Select(task => task with { IsTeamRetired = task.TeamName == "Art" }).ToList() };
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.Equal(["Art", "Omar Haddad"], page.FindAll(".is-gone bdi").Select(name => name.TextContent));

        page.Find("#template-subtask-3-details").Click();

        Assert.Equal(words, page.Find("#template-subtask-3-retired").TextContent);
        Assert.Empty(page.FindAll("#template-subtask-3-gone"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_reader_sees_what_it_holds_and_no_way_to_change_it(string code)
    {
        UseLanguage(code);

        IRenderedComponent<TaskTemplatePage> page = ShowToReader();

        Assert.Equal(["Cut the trailer", "Pick shots", "ترتيب اللقطات", "Mix sound"], page.FindAll(".template-task-view > span > bdi").Select(name => name.TextContent));
        Assert.Equal("new", page.Find("#template-task .rich-text strong").TextContent);
        Assert.Empty(page.FindAll("#task-template-form, #save-template, #delete-template, #last-change"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_editor_shows_the_template_while_it_still_reads_the_teams()
    {
        Server.Hold<ITaskTemplateService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneeChoicesAsync(default));

        IRenderedComponent<TaskTemplatePage> page = Show();

        Assert.Equal("Cut the trailer", page.Find("#template-task-name").GetAttribute("value"));
        Assert.Equal(DefaultServerAnswers.HUDA.Name, page.Find(".template-task-facts bdi").TextContent);
    }

    [Theory]
    [InlineData("en", "Edit the description of Cut the trailer", "Changed by Yusuf,")]
    [InlineData("ar", "تعديل وصف Cut the trailer", "آخر تعديل بواسطة Yusuf،")]
    public async Task The_description_of_a_saved_task_saves_itself_without_the_form_and_stays_after_its_details_are_folded(string code, string edit, string change)
    {
        UseLanguage(code);
        Server.Answer<ITaskTemplateService, SavedDescription>(service => service.DescribeTaskAsync(default!, default), new SavedDescription("Short", "<p>Short</p>", 1));
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.Contains("<strong>new</strong>", page.Find("#template-task-description-text").InnerHtml);
        Assert.Equal(edit, Plain(page.Find("#edit-template-task-description").GetAttribute("aria-label")!));

        page.Find("#template-subtask-1-details").Click();
        page.Find("#edit-template-subtask-1-description").Click();
        page.Find("#template-subtask-1-description").Input("Short");
        await page.LeaveTextAsync(_textArea, "template-subtask-1-description");
        page.Find("#template-subtask-1-details").Click();
        page.Find("#template-subtask-1-details").Click();

        TemplateTaskDescriptionForm sent = Assert.Single(Server.Sent<ITaskTemplateService, TemplateTaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default)));
        Assert.Equal((TaskTemplateAnswers.TRAILER, _template.Tasks[1].Id, "Short"), (sent.TemplateId, sent.TemplateTaskId, sent.Description));
        Assert.Equal("Short", page.Find("#template-subtask-1-description-text").TextContent.Trim());
        Assert.StartsWith(change, Plain(page.Find("#last-change").TextContent), StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default)));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task A_picture_shows_once_its_scan_ended_and_the_answers_typed_stay()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-task-name").Change("Typed");
        _template = _template with { Tasks = [_template.Tasks[0] with { DescriptionHtml = "<p><img src=\"/api/app/attachments/5\" alt=\"hero.png\"></p>" }, .. _template.Tasks.Skip(1)] };

        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, YUSUF.Id)));

        Assert.Single(page.FindAll("#template-task-description-text img"));
        Assert.Equal("Typed", page.Find("#template-task-name").GetAttribute("value"));
    }

    [Fact]
    public void Saving_sends_everything_the_template_holds_with_the_changes()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-name").Change("Trailer");
        page.Find("#template-task-name").Change("Cut a trailer");
        page.Find("#template-task-start").Change("2");
        page.Find("#template-subtask-add").Click();
        page.Find("#template-subtask-4").Change("Upload");
        page.Find("#template-subtask-4-details").Click();
        page.Find("#template-subtask-4-description").Input("Short");
        page.Find("#template-task-assignee").Click();
        Pick(page, DefaultServerAnswers.MONA.Name);
        page.Find("#template-subtask-1-details").Click();
        page.Find("#template-subtask-1-due").Change("");
        page.Find("#template-subtask-1-assignee").Click();
        Pick(page, "Unassigned");
        page.Find("#template-subtask-3").Change("Mix");
        page.Find("#task-template-form").Submit();

        TaskTemplateForm sent = Sent();
        Assert.Equal((TaskTemplateAnswers.TRAILER, 4, "Trailer"), (sent.TemplateId, sent.Version, sent.Name));
        TemplateTaskForm task = sent.Tasks[0];
        Assert.Equal(("Cut a trailer", 2, 5), (task.Name, task.StartAfter, task.DueAfter));
        Assert.Equal(("Upload", "Short"), (sent.Tasks[4].Name, sent.Tasks[4].Description));
        Assert.Equal(TemplateAssignee.Person(DefaultServerAnswers.MONA.Id, DefaultServerAnswers.CHARACTERS), task.Assignee);
        Assert.Equal((null, TemplateAssignee.NOBODY), (sent.Tasks[1].DueAfter, sent.Tasks[1].Assignee));
        Assert.Equal(("Mix", TemplateAssignee.Person(99, DefaultServerAnswers.ART)), (sent.Tasks[3].Name, sent.Tasks[3].Assignee));
    }

    [Theory]
    [InlineData("en", "Film was deleted, so the task goes to nobody until you choose someone else.")]
    [InlineData("ar", "حُذف الفريق Film، لذا لا تُسند المهمة إلى أحد حتى تختار غيره.")]
    public void A_deleted_team_is_marked_until_someone_picks_again_even_nobody(string code, string words)
    {
        UseLanguage(code);
        _template = _template with { Tasks = _template.Tasks.Select(task => task.Id == TaskTemplateAnswers.ORDER ? task with { Assignee = TemplateAssignee.NOBODY with { DeletedTeamId = 6 }, TeamName = null, DeletedTeamName = "Film" } : task).ToList() };
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.Equal(["Film", "Omar Haddad"], page.FindAll(".is-gone bdi").Select(name => name.TextContent));
        page.Find("#template-subtask-2-details").Click();
        Assert.Equal(words, page.Find("#template-subtask-2-deleted").TextContent);
        AssertFitsAPhone(page);

        page.Find("#template-subtask-2-assignee").Click();
        page.Find("#template-subtask-2-assignee-option-0").Click();

        Assert.Empty(page.FindAll("#template-subtask-2-deleted"));
        Assert.Equal("Omar Haddad", Assert.Single(page.FindAll(".is-gone bdi")).TextContent);
    }

    [Fact]
    public void The_assignees_are_nobody_whoever_uses_it_then_the_projects_team_and_the_other_teams()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();

        page.Find("#template-task-assignee").Click();

        Assert.Equal(["Unassigned", "Whoever uses the template", "الشخصيات (team)", "هدى الحربي", "منى السعود", "Art (team)", "Saad Al-Qahtani"],
            page.FindAll("#template-task-assignee-options .picker-option > bdi").Select(option => Plain(option.TextContent)));
        Assert.Equal(["الشخصيات", "Art"], page.FindAll("#template-task-assignee-options .picker-group").Select(group => group.TextContent));
    }

    [Theory]
    [InlineData("en", "For another team, the Due date becomes the Requested date, and there is no Start date.")]
    [InlineData("ar", "عند الإسناد إلى فريق آخر يصبح تاريخ الاستحقاق هو التاريخ المطلوب، ولا يُحدَّد تاريخ بدء.")]
    public void A_task_for_another_team_says_what_becomes_of_its_dates(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-subtask-1-details").Click();
        Assert.Empty(page.FindAll("#template-subtask-1-requested"));

        page.Find("#template-subtask-2-details").Click();

        Assert.Equal(words, page.Find("#template-subtask-2-requested").TextContent);
    }

    [Theory]
    [InlineData("en", "If whoever uses the template is not in \u2068الشخصيات\u2069, the Due date becomes the Requested date, and there is no Start date.")]
    [InlineData("ar", "إذا لم يكن من يستخدم القالب ضمن فريق \u2068الشخصيات\u2069 يصبح تاريخ الاستحقاق هو التاريخ المطلوب، ولا يُحدَّد تاريخ بدء.")]
    public void A_task_for_whoever_uses_the_template_says_what_becomes_of_its_dates_outside_the_team(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();

        Assert.Equal(Plain(words), Plain(page.Find("#template-task-requested").TextContent));

        page.Find("#template-task-due").Change("");
        Assert.Empty(page.FindAll("#template-task-requested"));
    }

    [Theory]
    [InlineData("en", "Details of Cut the trailer", "Assignee of Cut the trailer: Whoever uses the template", "Details of Pick shots", "Assignee of Pick shots: هدى الحربي")]
    [InlineData("ar", "تفاصيل Cut the trailer", "المُسنَد إليه في Cut the trailer: من يستخدم القالب", "تفاصيل Pick shots", "المُسنَد إليه في Pick shots: هدى الحربي")]
    public void The_fields_of_each_task_are_grouped_under_its_name(string code, string task, string taskAssignee, string subtask, string subtaskAssignee)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();

        page.Find("#template-subtask-1-details").Click();

        Assert.Equal([task, subtask], page.FindAll(".template-task-fields[role=group]").Select(LabelOf));
        Assert.Equal((taskAssignee, subtaskAssignee), (LabelOf(page.Find("#template-task-assignee")), LabelOf(page.Find("#template-subtask-1-assignee"))));

        static string LabelOf(IElement element) => Plain(element.GetAttribute("aria-label")!);
    }

    [Fact]
    public void Enter_in_a_subtask_adds_the_next_one_below_those_under_it()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();

        page.Find("#template-subtask-1").KeyDown("Enter");
        page.Find("#template-subtask-3").Change("Grade");
        page.Find("#template-subtask-add").Click();
        page.Find("#template-subtask-5").Change("Upload");
        page.Find("#task-template-form").Submit();

        Assert.Equal(["template-subtask-3", "template-subtask-5"], _elements.Focused);
        Assert.Equal([("Pick shots", 1), ("ترتيب اللقطات", 2), ("Grade", 1), ("Mix sound", 1), ("Upload", 1)], Outline());
    }

    [Fact]
    public void Subtasks_move_in_and_out_with_those_under_them()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.True(page.Find("#template-subtask-1-indent").HasAttribute("disabled"));
        Assert.True(page.Find("#template-subtask-1-outdent").HasAttribute("disabled"));

        page.Find("#template-subtask-3-indent").Click();
        page.Find("#template-subtask-3-indent").Click();
        Assert.True(page.Find("#template-subtask-3-indent").HasAttribute("disabled"));
        page.Find("#template-subtask-2-outdent").Click();
        page.Find("#task-template-form").Submit();

        Assert.Equal([("Pick shots", 1), ("ترتيب اللقطات", 1), ("Mix sound", 2)], Outline());
    }

    [Theory]
    [InlineData(3, "ArrowUp", "template-subtask-1-handle", "Mix sound 1, Pick shots 1, ترتيب اللقطات 2")]
    [InlineData(1, "ArrowDown", "template-subtask-2-handle", "Mix sound 1, Pick shots 1, ترتيب اللقطات 2")]
    [InlineData(2, "ArrowUp", "template-subtask-1-handle", "ترتيب اللقطات 1, Pick shots 1, Mix sound 1")]
    [InlineData(2, "ArrowDown", "template-subtask-3-handle", "Pick shots 1, Mix sound 1, ترتيب اللقطات 2")]
    [InlineData(1, "ArrowUp", "template-subtask-1-handle", "Pick shots 1, ترتيب اللقطات 2, Mix sound 1")]
    [InlineData(3, "ArrowDown", "template-subtask-3-handle", "Pick shots 1, ترتيب اللقطات 2, Mix sound 1")]
    public void The_arrow_keys_on_a_handle_move_a_subtask_with_those_under_it(int row, string key, string focused, string outline)
    {
        IRenderedComponent<TaskTemplatePage> page = Show();

        page.Find($"#template-subtask-{row}-handle").KeyDown(key);
        page.Find("#task-template-form").Submit();

        Assert.Equal([focused], _elements.Focused);
        Assert.Equal(outline, string.Join(", ", Outline().Select(task => $"{task.Name} {task.Depth}")));
    }

    [Theory]
    [InlineData(1, 3, "Mix sound 1, Pick shots 1, ترتيب اللقطات 2")]
    [InlineData(1, 2, "Pick shots 1, ترتيب اللقطات 2, Mix sound 1")]
    [InlineData(3, 1, "Mix sound 1, Pick shots 1, ترتيب اللقطات 2")]
    [InlineData(3, 2, "Pick shots 1, Mix sound 2, ترتيب اللقطات 2")]
    [InlineData(2, 3, "Pick shots 1, Mix sound 1, ترتيب اللقطات 2")]
    public async Task A_dragged_subtask_takes_those_under_it_along(int row, int position, string outline)
    {
        IRenderedComponent<TaskTemplatePage> page = Show();

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(row, null, position)));
        await page.Find("#task-template-form").SubmitAsync();

        Assert.Equal(outline, string.Join(", ", Outline().Select(task => $"{task.Name} {task.Depth}")));
    }

    [Fact]
    public void Removing_a_subtask_removes_those_under_it()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();

        page.Find("#template-subtask-1-remove").Click();
        page.Find("#task-template-form").Submit();

        Assert.Equal([("Mix sound", 1)], Outline());
    }

    [Theory]
    [InlineData("en", "A task template can have at most 100 subtasks.")]
    [InlineData("ar", "لا يزيد قالب المهمة على 100 مهمة فرعية.")]
    public void A_full_template_takes_no_more_subtasks(string code, string words)
    {
        UseLanguage(code);
        TemplateTaskView task = _template.Tasks[0];
        _template = _template with { Tasks = [task, .. Enumerable.Repeat(task with { Depth = 1 }, 100)] };

        IRenderedComponent<TaskTemplatePage> page = Show();

        Assert.Empty(page.FindAll("#template-subtask-add"));
        Assert.Equal(words, page.Find("#template-subtasks-full").TextContent);
    }

    [Theory]
    [InlineData("en", "Enter the task's name", "Use a whole number from 0 to 999.")]
    [InlineData("ar", "أدخل اسم المهمة", "استخدم عددًا صحيحًا من 0 إلى 999.")]
    public void Answers_that_break_their_rules_are_marked_and_their_details_open(string code, string name, string days)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-subtask-1").Change(" ");
        page.Find("#template-subtask-2-details").Click();
        page.Find("#template-subtask-2-due").Change("1000");
        page.Find("#template-subtask-2-details").Click();

        page.Find("#task-template-form").Submit();

        Assert.StartsWith(name, page.Find("#template-subtask-1-refusal").TextContent, StringComparison.Ordinal);
        Assert.Equal(days, page.Find("#template-subtask-2-due-refusal").TextContent);
        Assert.Empty(Server.CallsTo<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default)));
    }

    [Fact]
    public void A_Start_date_after_the_Due_date_is_marked_where_it_stands()
    {
        Server.Refuse<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default), Refusal.StartDateAfterDueDate);
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-subtask-1-details").Click();
        page.Find("#template-subtask-1-start").Change("3");
        page.Find("#template-subtask-1-details").Click();

        page.Find("#task-template-form").Submit();

        Assert.Equal("The Start date cannot be after the Due date.", page.Find("#template-subtask-1-start-refusal").TextContent);
        page.Find("#template-subtask-1-due").Change("4");
        Assert.Empty(page.FindAll("#template-subtask-1-start-refusal"));
    }

    [Theory]
    [InlineData("en", "That person is in no team the task can go to.")]
    [InlineData("ar", "هذا الشخص ليس في فريق يمكن أن تذهب إليه المهمة.")]
    public void The_tasks_whose_person_left_meanwhile_are_marked_until_someone_else_is_picked(string code, string words)
    {
        UseLanguage(code);
        TemplateAssignee huda = _template.Tasks[1].Assignee;
        _template = _template with { Tasks = [_template.Tasks[0] with { Assignee = huda }, .. _template.Tasks.Skip(1)] };
        IRenderedComponent<TaskTemplatePage> page = Show();
        Server.Fault<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default),
            new TemplateAssigneesRefusedException(new TemplateAssigneesRefusal(Refusal.AssigneeNotInTeam, [huda])));

        page.Find("#task-template-form").Submit();

        Assert.Equal([("template-task-assignee-refusal", words), ("template-subtask-1-assignee-refusal", words)], page.FindAll("#task-template-form [role=alert]").Select(alert => (alert.Id, alert.TextContent)));
        page.Find("#template-subtask-1-assignee").Click();
        Pick(page, DefaultServerAnswers.MONA.Name);
        Assert.Equal(["template-task-assignee-refusal"], page.FindAll("#task-template-form [role=alert]").Select(alert => alert.Id));
    }

    [Theory]
    [InlineData("en", "Omar saved this template", "Save mine over it", "Drop mine and see theirs")]
    [InlineData("ar", "حُفظ هذا القالب بواسطة Omar", "حفظ نسختي فوقه", "ترك نسختي وعرض المحفوظ")]
    public void Someone_elses_save_is_asked_about_before_it_is_replaced(string code, string who, string mine, string theirs)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-name").Change("Mine");
        SaveMeanwhile();

        page.Find("#task-template-form").Submit();

        Assert.StartsWith(who, page.Find("#template-saved-meanwhile span").TextContent, StringComparison.Ordinal);
        Assert.Equal((mine, theirs), (page.Find("#save-mine").TextContent.Trim(), page.Find("#see-theirs").TextContent.Trim()));
        Assert.Equal("Mine", page.Find("#template-name").GetAttribute("value"));

        Server.Answer<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default));
        page.Find("#save-mine").Click();

        Assert.Equal([(4, "Mine"), (5, "Mine")],
            Server.Sent<ITaskTemplateService, TaskTemplateForm>(service => service.ChangeTemplateAsync(default!, default)).Select(form => (form.Version, form.Name)));
        Assert.Empty(page.FindAll("#template-saved-meanwhile"));
    }

    [Fact]
    public void Seeing_theirs_drops_mine()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-name").Change("Mine");
        SaveMeanwhile();
        page.Find("#task-template-form").Submit();

        page.Find("#see-theirs").Click();

        Assert.Equal("Theirs", page.Find("#template-name").GetAttribute("value"));
        Assert.Empty(page.FindAll("#template-saved-meanwhile"));
    }

    [Theory]
    [InlineData("en", "is deleted. The tasks made from it stay as they are. A workspace admin can restore it for 30 days. Nobody is told.")]
    [InlineData("ar", "وتبقى المهام المُنشأة منه كما هي. يستطيع مسؤول مساحة العمل استعادته خلال 30 يومًا. ولا يُبلَّغ أحد.")]
    public void Deleting_asks_first_then_goes_back_to_the_list(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.EndsWith(words, page.Find("#delete-template-dialog p").TextContent.Trim(), StringComparison.Ordinal);

        page.Find("#delete-template-confirm").Click();

        Assert.Single(Server.CallsTo<ITaskTemplateService>(service => service.DeleteTemplateAsync(0, default)));
        Assert.EndsWith(ProjectLink.TaskTemplatesPathOf(DefaultServerAnswers.LAUNCH), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "This template does not exist.")]
    [InlineData("ar", "هذا القالب غير موجود.")]
    public void A_template_of_another_project_does_not_show(string code, string words)
    {
        UseLanguage(code);
        _template = _template with { Project = TaskTemplateAnswers.PROJECT with { Id = DefaultServerAnswers.IDEAS } };

        Assert.Equal(words, Show().Find("h1").TextContent.Trim());
    }

    /// <summary><paramref name="text" /> without the marks that keep a typed name's direction to itself.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    /// <summary>Picks <paramref name="choice" /> in the picker that is open.</summary>
    private static void Pick(IRenderedComponent<TaskTemplatePage> page, string choice) =>
        page.FindAll(".picker-option").First(option => Plain(option.TextContent).Trim() == choice).Click();

    private IRenderedComponent<TaskTemplatePage> Show() => Render<TaskTemplatePage>(parameters => parameters
        .Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)
        .Add(page => page.TemplateId, TaskTemplateAnswers.TRAILER)
        .AddCascadingValue(YUSUF));

    /// <summary>The page as someone who may not change the template reads it.</summary>
    private IRenderedComponent<TaskTemplatePage> ShowToReader()
    {
        _template = _template with { CanChange = false, LastChange = null };
        return Show();
    }

    private TaskTemplateForm Sent() => Assert.Single(Server.Sent<ITaskTemplateService, TaskTemplateForm>(service => service.ChangeTemplateAsync(default!, default)));

    /// <summary>The names and depths of the subtasks the page sent.</summary>
    private IReadOnlyList<(string Name, int Depth)> Outline() => Sent().Tasks.Skip(1).Select(task => (task.Name, task.Depth)).ToList();

    /// <summary>Has Omar save the template while the page holds an earlier version.</summary>
    private void SaveMeanwhile()
    {
        _template = _template with { Version = 5, Name = "Theirs", LastChange = new LastChange("Omar", TaskTemplateAnswers.CHANGED, false) };
        Server.Refuse<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default), Refusal.TaskTemplateSavedMeanwhile);
    }
}
