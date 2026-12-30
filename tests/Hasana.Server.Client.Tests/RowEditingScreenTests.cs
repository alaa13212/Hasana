using Bunit;
using Hasana.Application.Forms;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class RowEditingScreenTests : ProjectPageContextBase
{
    private const long OPEN = DefaultServerAnswers.SETUP_TASK;
    private const long EMPTY = 51;
    private const long PAUSED = 52;
    private const long OTHERS = 53;
    private const long SUBTASK = 41;

    private static readonly DateOnly DUE = new(2026, 12, 10);
    private static readonly PersonSummary HUDA = new(7, "Huda Karim", "huda@alnoor.example");

    private static readonly OfferedForm BANNER = new(71, "Banner request", 5, "Art") { LinkKey = new Guid("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01") };

    private static readonly SectionView TASKS = new(null, null,
    [
        new TaskRow(OPEN, "Set up the rig", WorkStatus.InProgress, 1, MONA, DueDate: DUE),
        new TaskRow(EMPTY, "Pick a palette", WorkStatus.ToDo, 0),
        new TaskRow(PAUSED, "Judge the walk", WorkStatus.InReview, 0, MONA, DueDate: DUE, IsPaused: true),
        new TaskRow(OTHERS, "Mix the sound", WorkStatus.ToDo, 0, MONA, DueDate: DUE),
    ]);

    public RowEditingScreenTests()
    {
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [TASKS] });
        Server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default),
        [
            new TaskRowRights(OPEN, true, new TaskDateRights(OPEN, true, true, "Design")),
            new TaskRowRights(EMPTY, true, new TaskDateRights(EMPTY, true, false, "Design")),
            new TaskRowRights(PAUSED, true, new TaskDateRights(PAUSED, false, false, "Design")),
            new TaskRowRights(SUBTASK, true, new TaskDateRights(SUBTASK, false, false, "Design")),
            new TaskRowRights(OTHERS, false, new TaskDateRights(OTHERS, false, false, "Sound")),
        ]);
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [HUDA, MONA]);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), []);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Assignee = MONA });
    }

    [Theory]
    [InlineData("en", "Assignee of Set up the rig: Mona Al-Saud", "Due date of Pick a palette: No due date")]
    [InlineData("ar", "المُسنَد إليه في Set up the rig: Mona Al-Saud", "تاريخ استحقاق Pick a palette: بدون تاريخ استحقاق")]
    public void Only_a_value_the_reader_may_change_is_a_button_named_for_its_task(string code, string assignee, string due)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowRows();

        Assert.Equal([$"assignee-of-{OPEN}", $"due-of-{OPEN}", $"assignee-of-{EMPTY}", $"due-of-{EMPTY}", $"assignee-of-{PAUSED}"], page.FindAll(".task-item .cell-button").Select(button => button.Id));
        Assert.Contains(assignee, PlainNameOf(page, $"#assignee-of-{OPEN}"));
        Assert.Contains(due, PlainNameOf(page, $"#due-of-{EMPTY}"));
        Assert.Single(page.FindAll($"#assignee-of-{EMPTY} .cell-empty"));
        Assert.Empty(page.FindAll($"#assignee-of-{OPEN} .cell-empty"));
        Assert.Contains("Mona Al-Saud", page.Find($"#task-{OTHERS}").TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Picking_a_person_reads_whom_the_task_can_go_to_only_then_and_assigns_it_without_opening_it()
    {
        IRenderedComponent<ProjectPage> page = ShowRows();
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.GetAssignableAsync(0, default)));

        page.Find($"#assignee-of-{OPEN}").Click();

        page.WaitForAssertion(() => Assert.Contains("Huda Karim", page.Find($"#assignee-of-{OPEN}-options").TextContent));
        page.FindAll($"#assignee-of-{OPEN}-options button").First(option => option.TextContent.Contains("Huda Karim", StringComparison.Ordinal)).Click();

        page.WaitForAssertion(() => Assert.Equal(HUDA.Id, Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default))).PersonId));
        Assert.Empty(page.FindAll(".task-pane-title"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Picking_a_person_on_a_row_or_a_subtasks_row_offers_the_forms_of_their_team_before_it_assigns(bool isSubtask)
    {
        AnswerByTask();
        Server.Answer<ITaskFormService, IReadOnlyList<OfferedForm>>(service => service.GetAssignmentFormsAsync(default!, default), [BANNER, BANNER with { Id = 72 }]);
        IRenderedComponent<ProjectPage> page = ShowRows();
        if (isSubtask)
            page.Find($"#task-expand-{OPEN}").Click();

        long task = isSubtask ? SUBTASK : OPEN;
        await PickHudaAsync(page, task);

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("#assignment-form-choices button").Count));
        AssignmentFormsQuery asked = Assert.Single(Server.Sent<ITaskFormService, AssignmentFormsQuery>(service => service.GetAssignmentFormsAsync(default!, default)));
        Assert.Equal((task, HUDA.Id), (asked.TaskId, asked.PersonId));
        Assert.Empty(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Empty(page.FindAll(".task-pane-title"));
    }

    [Fact]
    public async Task Assigning_a_second_row_while_the_forms_of_the_first_are_read_names_each_task_in_its_own_offer()
    {
        AnswerByTask();
        Server.Answer<ITaskService, AssignmentChangeResult>(service => service.AssignTaskAsync(default!, default), new AssignmentChangeResult { UndoToken = Guid.NewGuid(), AssigneeName = HUDA.Name, TeamName = "Art" });
        Server.Answer<ITaskFormService, IReadOnlyList<OfferedForm>>(service => service.GetAssignmentFormsAsync(default!, default), []);
        TaskCompletionSource<IReadOnlyList<OfferedForm>> first = Server.HoldNext<ITaskFormService, IReadOnlyList<OfferedForm>>(service => service.GetAssignmentFormsAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".task-item .cell-button")));

        await PickHudaAsync(page, OPEN);
        await PickHudaAsync(page, EMPTY);
        page.WaitForAssertion(() => Assert.Single(Offers));
        first.SetResult([]);

        page.WaitForAssertion(() => Assert.Equal(["Pick a palette", "Set up the rig"], Offers.Select(offer => offer.TaskName)));
    }

    [Fact]
    public void Escape_closes_the_picker_and_changes_nothing()
    {
        IRenderedComponent<ProjectPage> page = ShowRows();
        page.Find($"#due-of-{EMPTY}").Click();
        Assert.Equal("true", page.Find($"#due-of-{EMPTY}").GetAttribute("aria-expanded"));

        page.Find("[role=dialog].date-menu").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal("false", page.Find($"#due-of-{EMPTY}").GetAttribute("aria-expanded"));
        Assert.Empty(page.FindAll(".date-menu"));
        Assert.Empty(page.FindAll(".task-pane-title"));
    }

    [Fact]
    public void Picking_a_day_changes_only_the_due_date_of_that_task()
    {
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult());
        IRenderedComponent<ProjectPage> page = ShowRows();
        page.Find($"#due-of-{EMPTY}").Click();

        page.Find(".date-menu [data-date='2026-12-24']").Click();

        page.WaitForAssertion(() =>
        {
            ChangeDatesForm form = Assert.Single(Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default)));
            Assert.Equal((EMPTY, new DateOnly(2026, 12, 24)), (form.TaskId, form.Due?.Date));
            Assert.Null(form.Start);
        });
        Assert.Empty(page.FindAll(".task-pane-title"));
    }

    [Fact]
    public void A_range_typed_on_a_row_without_an_assignee_sets_the_due_date_alone()
    {
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult());
        IRenderedComponent<ProjectPage> page = ShowRows();
        page.Find($"#due-of-{EMPTY}").Click();

        page.Find($"#due-of-{EMPTY}-end").Input("20 dec - 24 dec");
        page.Find($"#due-of-{EMPTY}-end").KeyDown("Enter");

        page.WaitForAssertion(() =>
        {
            ChangeDatesForm form = Assert.Single(Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default)));
            Assert.Equal((new DateOnly(2026, 12, 24), null), (form.Due?.Date, form.Start));
        });
    }

    [Fact]
    public void Rows_stay_plain_when_what_the_reader_may_change_cannot_be_read()
    {
        Server.Fault<ITaskService>(service => service.GetRowRightsAsync(default!, default), new InvalidOperationException("The database is away."));

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() => Assert.NotEmpty(Server.CallsTo<ITaskService>(service => service.GetRowRightsAsync(default!, default))));
        Assert.Contains("Mona Al-Saud", page.Find($"#task-{OPEN}").TextContent);
        Assert.Empty(page.FindAll(".task-item .cell-button"));
    }

    [Fact]
    public void My_tasks_offers_the_due_date_of_a_row_too()
    {
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MyTaskLists.Of(new MyTaskRow(TASKS.Tasks[1], null, true)));

        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();

        page.WaitForAssertion(() => page.Find($"#my-task-{EMPTY} #due-of-{EMPTY}").Click());
        Assert.Single(page.FindAll(".date-menu"));
    }

    /// <summary>Has the server answer each task under its own id, the first with a subtask.</summary>
    private void AnswerByTask() => Server.Answer<ITaskService, long, TaskDetail>(service => service.GetTaskAsync(0, default), id => DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        Id = id,
        Assignee = null,
        SubtaskSections = [new SectionView(null, null, [new TaskRow(SUBTASK, "Skeleton", WorkStatus.ToDo, 0)])],
    });

    private static async Task PickHudaAsync(IRenderedComponent<ProjectPage> page, long task)
    {
        await page.WaitForElement($"#assignee-of-{task}").ClickAsync();
        page.WaitForAssertion(() => Assert.Contains("Huda Karim", page.Find($"#assignee-of-{task}-options").TextContent));
        page.FindAll($"#assignee-of-{task}-options button").First(option => option.TextContent.Contains("Huda Karim", StringComparison.Ordinal)).Click();
    }

    private static string PlainNameOf(IRenderedComponent<ProjectPage> page, string selector) =>
        string.Concat(page.Find(selector).GetAttribute("aria-label")!.Where(letter => letter is not ('\u2068' or '\u2069')));

    private IRenderedComponent<ProjectPage> ShowRows()
    {
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".task-item .cell-button")));
        return page;
    }
}
