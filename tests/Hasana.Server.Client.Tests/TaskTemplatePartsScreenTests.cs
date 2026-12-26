using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Tasks;
using Hasana.Domain.Attachments;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a Task template's page shows and changes of its tasks besides their names, assignees, dates and descriptions.</summary>
public sealed class TaskTemplatePartsScreenTests : LocalisedContextBase
{
    private const long POINTS = 61;
    private const long SIZE = 62;
    private const long IDEA_VOTES = 63;
    private const long URGENT = 71;
    private const long IDEA_TAG = 72;
    private const long BRIEF = 81;
    private const long UPLOADED = 82;

    private static readonly IReadOnlyList<CustomFieldOptionSummary> SIZES = [new(10, "Small"), new(11, "كبير")];

    private readonly StubBrowserFiles _files = new();
    private TaskTemplateDetail _template = WithParts();

    public TaskTemplatePartsScreenTests()
    {
        TemplateAnswers.LetWorkOnProjects(Server);
        Services.AddSingleton<IBrowserFiles>(_files);
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskTemplateService, TaskTemplateDetail>(service => service.GetTemplateAsync(0, default), () => _template);
        Server.Answer<ITaskTemplateService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneeChoicesAsync(default), TaskTemplateAnswers.TEAMS);
        Server.Answer<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default));
        Server.Answer<ICustomFieldService, long, IReadOnlyList<CustomFieldSummary>>(service => service.GetProjectFieldsAsync(0, default), projectId => projectId == DefaultServerAnswers.LAUNCH
            ? [new CustomFieldSummary(POINTS, "Points", CustomFieldKind.Number, []), new CustomFieldSummary(SIZE, "الحجم", CustomFieldKind.Dropdown, SIZES), new CustomFieldSummary(64, "Old", CustomFieldKind.Text, [], false)]
            : [new CustomFieldSummary(IDEA_VOTES, "Votes", CustomFieldKind.Number, [])]);
        Server.Answer<ITagService, long, IReadOnlyList<ProjectTagView>>(service => service.GetProjectTagsAsync(0, default), projectId => projectId == DefaultServerAnswers.LAUNCH
            ? [new ProjectTagView(URGENT, "Urgent", TagColour.Blue, [], false)]
            : [new ProjectTagView(IDEA_TAG, "فكرة", TagColour.Blue, [], false)]);
    }

    [Theory]
    [InlineData("en", "Every month", "Points|Tags|Followers|Also in projects", "Also in 2 private projects you can't see", "Tags|Followers|Blocked by", "Milestone")]
    [InlineData("ar", "كل شهر", "Points|الوسوم|المتابعون|في مشاريع أخرى أيضًا", "وفي مشروعين خاصين لا يمكنك رؤيتهما", "الوسوم|المتابعون|بانتظار", "معلم")]
    public void The_page_shows_everything_the_tasks_hold(string code, string repeat, string read, string privateProjects, string picked, string milestone)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> editor = Show();
        editor.Find("#template-subtask-3-details").Click();

        Assert.Equal(privateProjects, editor.Find("#template-task-private-projects").TextContent);
        Assert.Equal(picked.Split('|'), editor.FindAll("#template-subtask-3-fields .picked-field > label > .label").Select(label => label.TextContent));
        Assert.Contains(milestone, editor.Find("#template-subtask-3-fields").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(editor);

        _template = _template with { CanChange = false, LastChange = null };
        IRenderedComponent<TaskTemplatePage> page = Show();

        Assert.Contains(repeat, page.Find("#template-task .template-task-facts").TextContent, StringComparison.Ordinal);
        Assert.Equal(read.Split('|'), page.FindAll("#template-task dt").Select(name => name.TextContent));
        Assert.Equal(["5", "Urgent", "منى السعود"], page.FindAll("#template-task dd").Take(3).Select(value => value.TextContent.Trim()));
        Assert.Contains(privateProjects, page.FindAll("#template-task dd")[3].TextContent, StringComparison.Ordinal);
        Assert.Single(page.FindAll($"#template-files-{TaskTemplateAnswers.TASK}-{BRIEF}"));
        Assert.Empty(page.FindAll(".template-task-view > bdi, .template-link > bdi"));
        Assert.StartsWith("Pick shots", page.Find("#template-subtasks dd").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Contains(milestone, page.FindAll("#template-subtasks .template-task-facts")[^1].TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Saving_untouched_parts_keeps_them_and_a_change_of_each_is_sent()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find($"#template-task-field-{SIZE}").Change("2");
        page.Find("#template-task-repeat-kind").Change("5");
        page.Find($"#template-task-followers-remove-{DefaultServerAnswers.MONA.Id}").Click();
        page.Find("#template-task-followers").Change("1");
        page.Find("#task-template-form").Submit();

        TemplateTaskForm task = Sent().Tasks[0];
        Assert.Equal([(POINTS, 5m, null), (SIZE, null, 11)], task.Fields.Where(field => field.HasValue).Select(field => (field.FieldId, field.Number, field.OptionId)));
        Assert.Equal((RepeatKind.Yearly, URGENT, DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.IDEAS, BRIEF),
            (task.Repeat.Kind, Assert.Single(task.TagIds), Assert.Single(task.FollowerIds), Assert.Single(task.ProjectIds), Assert.Single(task.Files).AttachmentId));
        Assert.Equal([new TemplateTaskDependency(TaskTemplateAnswers.SHOTS, DependencyType.StartToStart)], Sent().Tasks[3].BlockedBy);
    }

    [Fact]
    public void Another_project_brings_its_fields_and_tags_to_the_task_and_those_below_and_takes_them_away()
    {
        _template = TaskTemplateAnswers.Trailer();
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-subtask-1-details").Click();
        Assert.Empty(page.FindAll($"#template-task-field-{IDEA_VOTES}, #template-subtask-1-field-{IDEA_VOTES}"));

        page.Find("#template-task-projects").Change("1");
        page.Find($"#template-task-field-{IDEA_VOTES}").Change("3");
        page.Find($"#template-subtask-1-field-{IDEA_VOTES}").Change("4");
        page.Find("#template-subtask-1-tags").Change("2");
        Assert.Contains("فكرة", page.Find("#template-subtask-1-tags-picked").TextContent, StringComparison.Ordinal);
        Assert.Equal(["Launch", "أفكار"], page.FindAll("#template-task-custom-fields > .label").Select(name => name.TextContent));

        page.Find($"#template-task-projects-remove-{DefaultServerAnswers.IDEAS}").Click();
        Assert.Empty(page.FindAll($"#template-task-field-{IDEA_VOTES}, #template-subtask-1-field-{IDEA_VOTES}, #template-subtask-1-tags-picked"));
        page.Find("#task-template-form").Submit();

        Assert.All(Sent().Tasks, task => Assert.False(task.Fields.Any(field => field.HasValue) || task.TagIds.Count > 0 || task.ProjectIds.Count > 0));
    }

    [Fact]
    public void The_fields_of_every_project_are_asked_for_at_once()
    {
        TaskTemplateDetail trailer = TaskTemplateAnswers.Trailer();
        _template = trailer with { Tasks = [trailer.Tasks[0] with { Projects = [new TemplateProject(DefaultServerAnswers.IDEAS, "أفكار")] }, .. trailer.Tasks.Skip(1)] };
        Server.HoldNext<ICustomFieldService, IReadOnlyList<CustomFieldSummary>>(service => service.GetProjectFieldsAsync(0, default));

        Show();

        Assert.Equal([DefaultServerAnswers.LAUNCH, DefaultServerAnswers.IDEAS], Server.Sent<ICustomFieldService, long>(service => service.GetProjectFieldsAsync(0, default)));
    }

    [Fact]
    public void A_new_subtask_can_be_waited_on_until_it_is_removed()
    {
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-subtask-add").Click();
        page.Find("#template-subtask-4").Change("Upload");
        page.Find("#template-subtask-4-details").Click();
        page.Find("#template-subtask-4-blockers").Change("3");
        page.Pick("template-subtask-4-blocker-3-type", 2);
        page.Find("#template-subtask-1-details").Click();
        page.Find("#template-subtask-1-blockers").Change("2");
        Assert.Contains("Upload", page.Find("#template-subtask-1-blocked-by").TextContent, StringComparison.Ordinal);
        page.Find("#task-template-form").Submit();

        IReadOnlyList<TemplateTaskForm> sent = Sent().Tasks;
        Assert.True(sent[4].Key < 0);
        Assert.Equal(new TemplateTaskDependency(TaskTemplateAnswers.SOUND, DependencyType.FinishToFinish), Assert.Single(sent[4].BlockedBy));
        Assert.Equal(sent[4].Key, Assert.Single(sent[1].BlockedBy).BlockingKey);

        page.Find("#template-subtask-4-remove").Click();
        Assert.Empty(page.FindAll("#template-subtask-1-blocked-by"));
    }

    [Theory]
    [InlineData("en", "The task repeats only in this project's team. For another team it does not repeat.")]
    [InlineData("ar", "تتكرر المهمة داخل فريق هذا المشروع فقط. ولا تتكرر عند إسنادها إلى فريق آخر.")]
    public void Only_a_task_with_a_Due_date_repeats_and_a_Milestone_has_one_date(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();
        Assert.Equal(words, page.Find("#template-task-no-repeat").TextContent);

        page.Find("#template-task-milestone").Change(true);
        Assert.Empty(page.FindAll("#template-task-start"));
        page.Find("#template-task-due").Change("");
        Assert.Empty(page.FindAll("#template-task-repeat-kind, #template-task-no-repeat"));
        page.Find("#task-template-form").Submit();

        TemplateTaskForm task = Sent().Tasks[0];
        Assert.Equal((true, null, null, null), (task.IsMilestone, task.StartAfter, task.DueAfter, task.Repeat.Kind));
    }

    [Fact]
    public void A_Backlog_offers_no_Milestones()
    {
        _template = TaskTemplateAnswers.Trailer() with { Project = TaskTemplateAnswers.PROJECT with { Kind = ProjectKind.Backlog } };

        Assert.Empty(Show().FindAll("#template-task-milestone"));
    }

    [Theory]
    [InlineData("en", "Choose at least one weekday.")]
    [InlineData("ar", "اختر يومًا واحدًا على الأقل من أيام الأسبوع.")]
    public void A_weekly_Repeat_without_days_opens_the_subtask_it_is_wrong_in(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskTemplatePage> page = Show();
        page.Find("#template-subtask-1-details").Click();
        page.Find("#template-subtask-1-repeat-kind").Change("2");
        page.Find("#template-subtask-1-details").Click();

        page.Find("#task-template-form").Submit();

        Assert.Equal(words, page.Find("#template-subtask-1-repeat-weekdays-refusal").TextContent);
        Assert.Empty(Server.CallsTo<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default)));
    }

    [Fact]
    public void Files_are_uploaded_for_the_template_and_only_an_unsaved_one_is_forgotten_when_taken_off()
    {
        Server.Answer<IAttachmentService>(service => service.RemoveAsync(0, default));
        Server.Answer<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default), new Dictionary<long, ScanState> { [UPLOADED] = ScanState.Scanning });
        _files.Answer.Add(new SentFile("shots.png", 10, UPLOADED));
        IRenderedComponent<TaskTemplatePage> page = Show();

        page.Find("#template-task-attach-file").Change("");
        page.Find("#template-task-attach-link-url").Change("https://figma.com/a");
        page.Find("#template-task-attach-link-form").Submit();

        Assert.Equal(AttachmentRoutes.UploadPathOf(new AttachmentPlace { TaskTemplateId = TaskTemplateAnswers.TRAILER }), Assert.Single(_files.Sent).Address);
        Assert.Empty(page.FindAll("#task-template-form form"));
        Assert.Equal(["brief.png", "shots.png", "https://figma.com/a"], page.FindAll("#template-task-files .attachment-chip > :first-child").Select(chip => chip.TextContent.Trim()));
        Assert.Single(page.FindAll($"#template-task-file-{UPLOADED} .badge"));

        page.Find($"#drop-template-task-file-{BRIEF}").Click();
        Assert.Empty(Server.CallsTo<IAttachmentService>(service => service.RemoveAsync(0, default)));
        page.Find($"#drop-template-task-file-{UPLOADED}").Click();
        Assert.Single(Server.CallsTo<IAttachmentService>(service => service.RemoveAsync(0, default)));
        page.Find("#task-template-form").Submit();

        Assert.Equal([new TemplateFile(string.Empty, Url: "https://figma.com/a")], Sent().Tasks[0].Files);
    }

    [Theory]
    [InlineData("en", "A task cannot wait on itself, directly or through other tasks.")]
    [InlineData("ar", "لا يمكن أن تنتظر مهمة نفسها، مباشرة أو عبر مهام أخرى.")]
    public void Subtasks_that_wait_on_each_other_are_refused_in_words(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<ITaskTemplateService>(service => service.ChangeTemplateAsync(default!, default), Refusal.DependencyCycle);
        IRenderedComponent<TaskTemplatePage> page = Show();

        page.Find("#task-template-form").Submit();

        Assert.Contains(words, page.Find("#task-template-form [role=alert]").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The trailer's template, its task holding one of everything and its last subtask a Milestone that waits on the first.</summary>
    private static TaskTemplateDetail WithParts()
    {
        TaskTemplateDetail template = TaskTemplateAnswers.Trailer();
        TemplateTaskView task = template.Tasks[0] with
        {
            Repeat = new RepeatPattern(RepeatKind.Monthly, RepeatUnit.Day, 1, []),
            Fields = [new TaskFieldView(POINTS, "Points", CustomFieldKind.Number, [], null, 5m, null, ProjectId: DefaultServerAnswers.LAUNCH)],
            Tags = [new TagSummary(URGENT, "Urgent", TagColour.Blue)],
            Followers = [DefaultServerAnswers.MONA],
            Projects = [new TemplateProject(DefaultServerAnswers.IDEAS, "أفكار")],
            PrivateProjectCount = 2,
            Files = [new AttachmentView(BRIEF, "brief.png", null, 10, true, DefaultServerAnswers.HUDA, TaskTemplateAnswers.CHANGED)],
        };
        return template with { Tasks = [task, template.Tasks[1], template.Tasks[2], template.Tasks[3] with { IsMilestone = true, DueAfter = 6, BlockedBy = [new TemplateTaskDependency(TaskTemplateAnswers.SHOTS, DependencyType.StartToStart)] }] };
    }

    private IRenderedComponent<TaskTemplatePage> Show() => Render<TaskTemplatePage>(parameters => parameters
        .Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)
        .Add(page => page.TemplateId, TaskTemplateAnswers.TRAILER));

    private TaskTemplateForm Sent() => Assert.Single(Server.Sent<ITaskTemplateService, TaskTemplateForm>(service => service.ChangeTemplateAsync(default!, default)));
}
