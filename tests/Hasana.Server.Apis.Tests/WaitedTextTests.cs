using Hasana.Application.Activity;
using Hasana.Application.DeviceCopies;
using Hasana.Application.Goals;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.RichText;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Texts written without a connection and sent later, and the copies a device keeps meanwhile.</summary>
public sealed class WaitedTextTests(PostgresContainer postgres) : IAsyncLifetime
{

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly Guid _editor = Guid.NewGuid();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _writer = null!;
    private TestWorkspace.Member _colleague = null!;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _writer = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _colleague = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _project = await _writer.CreateProjectAsync("Spring release", _art);
        _task = await _writer.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_text_that_waited_replaces_what_its_writer_had_read()
    {
        int read = (await DescribeAsync(_colleague, new TaskDescriptionForm { TaskId = _task, Description = "Draw" })).Version;

        SavedDescription saved = await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read) });

        Assert.Equal("Draw and ink", saved.Description);
    }

    [Fact]
    public async Task A_text_that_waited_is_refused_once_someone_else_wrote_and_what_they_wrote_stays()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw" })).Version;
        await DescribeAsync(_colleague, new TaskDescriptionForm { TaskId = _task, Description = "Draw in blue" });

        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile, () => DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read) }));

        Assert.Equal("Draw in blue", (await _writer.Tasks.GetTaskAsync(_task, Ct)).Description);
    }

    [Fact]
    public async Task A_text_that_waited_may_be_sent_again_after_a_save_whose_answer_was_lost()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw", Turn = TurnOf(1) })).Version;
        await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and", Over = WaitedOver(read), Turn = TurnOf(2) });

        SavedDescription again = await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read), Turn = TurnOf(3) });

        Assert.Equal("Draw and ink", again.Description);
    }

    [Fact]
    public async Task Two_saves_whose_answers_were_lost_do_not_make_their_writer_conflict_with_themselves()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw", Turn = TurnOf(1) })).Version;
        await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and", Over = WaitedOver(read), Turn = TurnOf(2) });
        await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read), Turn = TurnOf(3) });

        SavedDescription third = await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink it", Over = WaitedOver(read), Turn = TurnOf(4) });

        Assert.Equal("Draw and ink it", third.Description);
    }

    [Fact]
    public async Task What_a_page_opened_again_goes_on_from_is_no_conflict_until_somebody_else_writes()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw", Turn = TurnOf(1) })).Version;
        await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and", Over = WaitedOver(read), Turn = TurnOf(2) });
        TaskDescriptionForm typedOn = new() { TaskId = _task, Description = "Draw and ink", Over = new WrittenOver { Version = read, After = [TurnOf(2)] }, Turn = new SaveTurn { EditorId = Guid.NewGuid(), Number = 3 } };

        Assert.Equal("Draw and ink", (await DescribeAsync(_writer, typedOn)).Description);

        await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw in the first tab", Turn = TurnOf(3) });
        typedOn.Turn = new SaveTurn { EditorId = Guid.NewGuid(), Number = 3 };
        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile, () => DescribeAsync(_writer, typedOn));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public async Task An_early_save_whose_answer_was_lost_is_no_conflict_after_the_page_was_opened_twice_more(int lastNumber)
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw", Turn = TurnOf(1) })).Version;
        await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and", Over = WaitedOver(read), Turn = TurnOf(2) });
        SaveTurn neverSent = new() { EditorId = Guid.NewGuid(), Number = 1 };
        TaskDescriptionForm typedOn = new()
        {
            TaskId = _task,
            Description = "Draw and ink it",
            Over = new WrittenOver { Version = read, After = [TurnOf(lastNumber), neverSent] },
            Turn = new SaveTurn { EditorId = Guid.NewGuid(), Number = 1 },
        };

        Assert.Equal("Draw and ink it", (await DescribeAsync(_writer, typedOn)).Description);

        await DescribeAsync(_colleague, new TaskDescriptionForm { TaskId = _task, Description = "Draw in blue" });
        typedOn.Turn = new SaveTurn { EditorId = Guid.NewGuid(), Number = 1 };
        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile, () => DescribeAsync(_writer, typedOn));
    }

    [Fact]
    public async Task A_text_taken_before_its_answer_was_lost_is_done_when_sent_again_and_asks_nothing()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw", Turn = TurnOf(1) })).Version;
        TaskDescriptionForm lost = new() { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read), Turn = TurnOf(2) };
        await DescribeAsync(_writer, lost);
        await DescribeAsync(_colleague, new TaskDescriptionForm { TaskId = _task, Description = "Draw in blue" });

        SavedDescription again = await DescribeAsync(_writer, lost);

        Assert.Equal(("Draw in blue", true), (again.Description, again.IsNewer));
        Assert.Equal("Draw in blue", (await _writer.Tasks.GetTaskAsync(_task, Ct)).Description);
    }

    [Fact]
    public async Task What_somebody_added_after_a_save_whose_answer_was_lost_is_not_replaced()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw", Turn = TurnOf(1) })).Version;
        await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and", Over = WaitedOver(read), Turn = TurnOf(2) });
        await _colleague.Tasks.AddToTaskDescriptionAsync(new TaskDescriptionAdditionForm { TaskId = _task, Markdown = "with care" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile, () => DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read), Turn = TurnOf(3) }));
    }

    [Fact]
    public async Task The_record_of_an_editors_last_save_goes_after_ninety_days()
    {
        await using TestWorkspace own = await TestWorkspace.StartAloneAsync(postgres);
        await using HasanaDbContext db = own.Server.OpenDatabase();
        db.TakenSaves.Add(new TakenSave { EditorId = _editor, Number = 1, Version = 1, TakenAt = own.Server.Clock.GetUtcNow() });
        await db.SaveChangesAsync(Ct);
        own.Server.Clock.Advance(TakenSave.KEPT_FOR - TimeSpan.FromMinutes(1));
        await own.Server.RunCheckAsync<OldTakenSaveWorker>();
        Assert.True(await db.TakenSaves.AnyAsync(Ct));

        own.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await own.Server.RunCheckAsync<OldTakenSaveWorker>();

        Assert.False(await db.TakenSaves.AnyAsync(Ct));
    }

    [Fact]
    public async Task A_change_by_nobodys_editor_is_not_taken_for_the_writers_own_save()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw", Turn = TurnOf(1) })).Version;
        await _colleague.Tasks.AddToTaskDescriptionAsync(new TaskDescriptionAdditionForm { TaskId = _task, Markdown = "with care" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile, () => DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read), Turn = TurnOf(2) }));
    }

    [Fact]
    public async Task The_same_text_written_by_two_people_is_no_conflict()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw" })).Version;
        await DescribeAsync(_colleague, new TaskDescriptionForm { TaskId = _task, Description = "Draw in blue" });

        Assert.Equal("Draw in blue", (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw in blue", Over = WaitedOver(read) })).Description);
    }

    [Fact]
    public async Task A_projects_description_that_waited_is_refused_too()
    {
        SavedDescription read = await Overviews(_writer).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = "Ship" }, Ct);
        await Overviews(_colleague).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = "Ship in May" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile,
            () => Overviews(_writer).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = "Ship soon", Over = WaitedOver(read.Version) }, Ct));
    }

    [Fact]
    public async Task A_device_learns_which_of_its_copies_the_person_may_still_read()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long secret = await _writer.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _writer.QuickAddAsync(secret, "Merge teams");
        CopiedItems copied = new() { TaskIds = [_task, secretTask, TestWorkspace.UNKNOWN_ID], ProjectIds = [_project, secret] };

        CopiedItems readable = await _workspace.Server.Api<IDeviceCopyService>(omar.Browser).GetReadableAsync(copied, Ct);
        CopiedItems all = await _workspace.Server.Api<IDeviceCopyService>(_writer.Browser).GetReadableAsync(copied, Ct);

        Assert.Equal([_task], readable.TaskIds);
        Assert.Equal([_project], readable.ProjectIds);
        Assert.Equal([_task, secretTask], all.TaskIds.Order());
        Assert.Equal([_project, secret], all.ProjectIds.Order());
    }

    [Fact]
    public async Task A_device_with_many_copies_learns_of_every_one()
    {
        long last = await _writer.QuickAddAsync(_project, "Ink");
        List<long> many = [_task, .. Enumerable.Range(1, 250).Select(number => TestWorkspace.UNKNOWN_ID + number), last];

        CopiedItems readable = await _workspace.Server.Api<IDeviceCopyService>(_writer.Browser).GetReadableAsync(new CopiedItems { TaskIds = many }, Ct);

        Assert.Equal([_task, last], readable.TaskIds);
    }

    [Fact]
    public async Task A_device_gets_the_tasks_the_person_may_read_as_the_task_pane_reads_them()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long secret = await _writer.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _writer.QuickAddAsync(secret, "Merge teams");
        IDeviceCopyService copies = _workspace.Server.Api<IDeviceCopyService>(omar.Browser);

        CopiedTask copied = Assert.Single(await copies.GetTasksAsync(new CopiedTasksQuery { TaskIds = [secretTask, _task, TestWorkspace.UNKNOWN_ID] }, Ct));

        Assert.Equivalent(await omar.Tasks.GetTaskAsync(_task, Ct), copied.Task);
        Assert.Equivalent(await _workspace.Server.Api<ITaskActivityService>(omar.Browser).GetActivityAsync(_task, Ct), copied.Activity);
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyCopiedItems, () => copies.GetTasksAsync(new CopiedTasksQuery { TaskIds = [.. Enumerable.Repeat(_task, CopiedTasksQuery.MAX_COUNT + 1)] }, Ct));
    }

    [Fact]
    public async Task A_device_learns_which_teams_the_person_still_triages_for()
    {
        long sales = await _workspace.CreateTeamAsync("Sales");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (sales, TeamRole.Dispatcher));

        CopiedItems readable = await _workspace.Server.Api<IDeviceCopyService>(omar.Browser).GetReadableAsync(new CopiedItems { TriagedTeamIds = [_art, sales, TestWorkspace.UNKNOWN_ID] }, Ct);

        Assert.Equal([sales], readable.TriagedTeamIds);
    }

    [Fact]
    public async Task A_goals_description_that_waited_is_refused_too()
    {
        long goal = await Goals(_writer).CreateGoalAsync(new NewGoalForm { Name = "Double installs", TeamId = _art, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1) }, Ct);
        SavedDescription read = await Goals(_writer).DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = "Installs" }, Ct);
        await Goals(_colleague).DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = "Installs on phones" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile,
            () => Goals(_writer).DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = "All installs", Over = WaitedOver(read.Version) }, Ct));
    }

    private static WrittenOver WaitedOver(int version) => new() { Version = version };

    private IProjectOverviewService Overviews(TestWorkspace.Member member) => _workspace.Server.Api<IProjectOverviewService>(member.Browser);

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);

    private SaveTurn TurnOf(int number) => new() { EditorId = _editor, Number = number };

    private static Task<SavedDescription> DescribeAsync(TestWorkspace.Member writer, TaskDescriptionForm form) => writer.Tasks.DescribeTaskAsync(form, Ct);
}
