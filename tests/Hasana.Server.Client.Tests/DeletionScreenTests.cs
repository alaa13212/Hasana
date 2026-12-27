using Bunit;
using Hasana.Application.Deletion;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class DeletionScreenTests : LocalisedContextBase
{
    private static readonly SignedInPerson MEMBER = new(2, "Sara Al-Qahtani", false, HasLetterShortcuts: true);
    private static readonly DateTimeOffset DELETED = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly PersonSummary MONA = new(7, "Mona Al-Saud", "mona@alnoor.example");

    public DeletionScreenTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        ComponentFactories.AddStub<ProjectTags>();
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DELETED));
    }

    [Theory]
    [InlineData("en", "Deleted items", "Task", "Restore", "Purge", "Nothing is deleted.")]
    [InlineData("ar", "العناصر المحذوفة", "مهمة", "استعادة", "محو نهائي", "لا شيء محذوف.")]
    public void An_admin_restores_and_purges_what_is_deleted_in_their_language(string code, string title, string kind, string restore, string purge, string empty)
    {
        UseLanguage(code);
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Task, 21, "Set up the rig", "Launch", MONA, DELETED, DELETED.AddDays(30), null)]);
        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(kind, page.Find("#deleted-Task-21 .badge").TextContent);
        Assert.Contains("Set up the rig", page.Find("#deleted-Task-21").TextContent, StringComparison.Ordinal);
        Assert.Equal(restore, page.Find("#restore-Task-21").TextContent.Trim());
        Assert.Equal(purge, page.Find("#purge-Task-21").TextContent.Trim());
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default), []);
        page.Find("#restore-Task-21").Click();

        DeletedItemForm sent = Assert.Single(Server.Sent<IDeletionService, DeletedItemForm>(service => service.RestoreAsync(default!, default)));
        Assert.Equal((DeletedKind.Task, 21L), (sent.Kind, sent.Id));
        Assert.Equal(empty, page.Find("p.text-muted").TextContent);
    }

    [Theory]
    [InlineData("en", "Goal", "In Art", "Organisation goal")]
    [InlineData("ar", "هدف", "في Art", "هدف المنظمة")]
    public void A_deleted_goal_says_which_team_it_was_of_or_that_it_was_the_Organisations(string code, string kind, string within, string organisation)
    {
        UseLanguage(code);
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Goal, 4, "Grow", "Art", MONA, DELETED, DELETED.AddDays(30), null), new DeletedItem(DeletedKind.Goal, 5, "Enter Egypt", null, MONA, DELETED, DELETED.AddDays(30), null)]);

        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.Equal(kind, page.Find("#deleted-Goal-4 .badge").TextContent);
        Assert.Contains(within, page.Find("#deleted-Goal-4").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty), StringComparison.Ordinal);
        Assert.Contains(organisation, page.Find("#deleted-Goal-5").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", DeletedKind.Form, "Form")]
    [InlineData("ar", DeletedKind.Form, "نموذج")]
    [InlineData("en", DeletedKind.ProjectTemplate, "Project template")]
    [InlineData("ar", DeletedKind.ProjectTemplate, "قالب مشروع")]
    [InlineData("en", DeletedKind.TaskTemplate, "Task template")]
    [InlineData("ar", DeletedKind.TaskTemplate, "قالب مهمة")]
    public void A_deleted_form_or_template_is_listed_as_what_it_is_and_restored(string code, DeletedKind kind, string words)
    {
        UseLanguage(code);
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default), [new DeletedItem(kind, 4, "Banner request", "Launch", MONA, DELETED, DELETED.AddDays(30), null)]);
        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.Equal(words, page.Find($"#deleted-{kind}-4 .badge").TextContent);
        AssertFitsAPhone(page);
        page.Find($"#restore-{kind}-4").Click();

        DeletedItemForm sent = Assert.Single(Server.Sent<IDeletionService, DeletedItemForm>(service => service.RestoreAsync(default!, default)));
        Assert.Equal((kind, 4L), (sent.Kind, sent.Id));
    }

    [Fact]
    public void A_restored_item_leaves_at_once_and_comes_back_with_the_reason_when_that_is_refused()
    {
        UseLanguage("en");
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Task, 21, "Set up the rig", "Launch", MONA, DELETED, DELETED.AddDays(30), null)]);
        TaskCompletionSource<object?> restoring = Server.Hold<IDeletionService>(service => service.RestoreAsync(default!, default));
        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        page.Find("#restore-Task-21").Click();

        Assert.Empty(page.FindAll("#deleted-Task-21"));
        restoring.SetException(new RefusedException(Refusal.UnknownDeletedItem));
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#deleted-Task-21")));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void Purging_asks_first_and_then_removes_the_item_for_good()
    {
        UseLanguage("en");
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Project, 3, "Launch", "Art", MONA, DELETED, DELETED.AddDays(30), null)]);
        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        page.Find("#purge-Project-3").Click();
        Assert.Empty(Server.CallsTo<IDeletionService>(service => service.PurgeAsync(default!, default)));
        page.Find("#purge-Project-3-confirm").Click();

        DeletedItemForm sent = Assert.Single(Server.Sent<IDeletionService, DeletedItemForm>(service => service.PurgeAsync(default!, default)));
        Assert.Equal((DeletedKind.Project, 3L), (sent.Kind, sent.Id));
    }

    [Theory]
    [InlineData("en", DeletedKind.Task, DeletedKind.Project, "Launch", "Its project Launch is deleted too. Restore that first.")]
    [InlineData("ar", DeletedKind.Task, DeletedKind.Project, "Launch", "مشروعه Launch محذوف أيضًا. استعده أولًا.")]
    [InlineData("en", DeletedKind.Task, DeletedKind.Task, "Set up the rig", "Its parent task Set up the rig is deleted too. Restore that first.")]
    [InlineData("ar", DeletedKind.Task, DeletedKind.Task, "Set up the rig", "المهمة Set up the rig التي هي فرعية منها محذوفة أيضًا. استعدها أولًا.")]
    [InlineData("en", DeletedKind.Attachment, DeletedKind.Task, "Set up the rig", "Its task Set up the rig is deleted too. Restore that first.")]
    [InlineData("ar", DeletedKind.Comment, DeletedKind.Task, "Set up the rig", "مهمته Set up the rig محذوفة أيضًا. استعدها أولًا.")]
    [InlineData("en", DeletedKind.Attachment, DeletedKind.Comment, "Looks good", "Its comment Looks good is deleted too. Restore that first.")]
    [InlineData("ar", DeletedKind.Attachment, DeletedKind.Comment, "Looks good", "تعليقه Looks good محذوف أيضًا. استعده أولًا.")]
    [InlineData("en", DeletedKind.Form, DeletedKind.Project, "Launch", "Its project Launch is deleted too. Restore that first.")]
    [InlineData("en", DeletedKind.TaskTemplate, DeletedKind.ProjectTemplate, "Campaign", "Its project template Campaign is deleted too. Restore that first.")]
    [InlineData("ar", DeletedKind.TaskTemplate, DeletedKind.ProjectTemplate, "Campaign", "قالب المشروع Campaign الذي ينتمي إليه محذوف أيضًا. استعده أولًا.")]
    public void An_item_says_which_deleted_item_has_to_come_back_first_and_cannot_be_restored_yet(string code, DeletedKind kind, DeletedKind container, string name, string note)
    {
        UseLanguage(code);
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(kind, 5, "hero.png", "Sketch", MONA, DELETED, DELETED.AddDays(30), new DeletedContainer(container, name))]);

        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.True(page.Find($"#restore-{kind}-5").HasAttribute("disabled"));
        Assert.Contains(note, page.Find($"#deleted-{kind}-5").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Comment with files only")]
    [InlineData("ar", "تعليق بملفات فقط")]
    public void A_comment_of_files_alone_is_named_by_its_files_and_when_it_is_the_deleted_one_in_a_row_too(string code, string words)
    {
        UseLanguage(code);
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
        [
            new DeletedItem(DeletedKind.Comment, 5, string.Empty, "Set up the rig", MONA, DELETED, DELETED.AddDays(30), null),
            new DeletedItem(DeletedKind.Attachment, 6, "hero.png", "Set up the rig", MONA, DELETED, DELETED.AddDays(30), new DeletedContainer(DeletedKind.Comment, string.Empty)),
        ]);

        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.Contains(words, page.Find("#deleted-Comment-5").TextContent, StringComparison.Ordinal);
        Assert.Contains(words, page.Find("#deleted-Attachment-6").TextContent, StringComparison.Ordinal);
        Assert.False(page.Find("#restore-Comment-5").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("en", "Launch and what goes with it are removed for good. This cannot be undone.", "Deleted items are kept for 30 days")]
    [InlineData("ar", "يُمحى Launch وما يتبعه نهائيًا. لا يمكن التراجع عن ذلك.", "تبقى العناصر المحذوفة 30 يومًا")]
    public void The_purge_dialog_names_what_goes_and_the_page_says_how_long_deleted_items_are_kept(string code, string warning, string intro)
    {
        UseLanguage(code);
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Project, 3, "Launch", "Art", MONA, DELETED, DELETED.AddDays(30), null)]);

        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.Contains(warning, page.Find("#purge-Project-3-dialog").TextContent, StringComparison.Ordinal);
        Assert.Contains(intro, page.Find("main, div").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Only a workspace admin can do this.")]
    [InlineData("ar", "لا يستطيع ذلك إلا مسؤول مساحة العمل.")]
    public void A_member_is_told_the_deleted_list_is_not_theirs(string code, string refusal)
    {
        UseLanguage(code);

        IRenderedComponent<DeletedPage> page = Render<DeletedPage>(parameters => parameters.AddCascadingValue(MEMBER));

        Assert.Equal(refusal, page.Find("p").TextContent);
        Assert.Empty(page.FindAll("li"));
        Assert.Empty(Server.CallsTo<IDeletionService>(service => service.GetDeletedAsync(default)));
    }

    [Fact]
    public void The_deleted_list_fits_a_phone()
    {
        UseLanguage("en");
        Server.Answer<IDeletionService, IReadOnlyList<DeletedItem>>(service => service.GetDeletedAsync(default),
            [new DeletedItem(DeletedKind.Attachment, 9, "hero.png", "Set up the rig", MONA, DELETED, DELETED.AddDays(30), null)]);

        AssertFitsAPhone(Render<DeletedPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN)));
    }

    [Theory]
    [InlineData("en", "Delete task", "for 30 days")]
    [InlineData("ar", "حذف المهمة", "خلال 30 يومًا")]
    public void Whoever_may_delete_a_task_confirms_before_it_goes(string code, string label, string days)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { CanDelete = true });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(item => item.TaskId, DefaultServerAnswers.SETUP_TASK));

        pane.Find("#task-actions-button").Click();
        Assert.Equal(label, pane.Find("#delete-task").TextContent);
        Assert.Contains(days, pane.Find("#delete-task-dialog").TextContent, StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<IDeletionService>(service => service.DeleteTaskAsync(0, default)));
        pane.Find("#delete-task-confirm").Click();

        Assert.Equal([DefaultServerAnswers.SETUP_TASK], Server.Sent<IDeletionService, long>(service => service.DeleteTaskAsync(0, default)));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Deleting_a_task_a_rule_uses_names_the_rule(string code)
    {
        UseLanguage(code);
        Server.AnswerOneRuleUse();
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { CanDelete = true });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(item => item.TaskId, DefaultServerAnswers.SETUP_TASK));

        pane.Find("#task-actions-button").Click();
        pane.Find("#delete-task").Click();

        pane.AssertNamesRuleUse(Server, ("delete-task-uses-rules", RuleThing.Task, [DefaultServerAnswers.SETUP_TASK]));
        Assert.False(pane.Find("#delete-task-confirm").HasAttribute("disabled"));
    }

    [Fact]
    public void Someone_who_may_not_delete_a_task_is_offered_no_button()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(item => item.TaskId, DefaultServerAnswers.SETUP_TASK));

        Assert.Empty(pane.FindAll("#delete-task"));
    }

    [Fact]
    public void The_task_pane_with_its_menu_open_fits_a_phone()
    {
        UseLanguage("ar");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { CanDelete = true });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(item => item.TaskId, DefaultServerAnswers.SETUP_TASK));

        pane.Find("#task-actions-button").Click();

        AssertFitsAPhone(pane);
    }
}
