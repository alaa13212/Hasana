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

namespace Hasana.Server.Apis.Tests;

/// <summary>Texts written without a connection and sent later, and the copies a device keeps meanwhile.</summary>
public sealed class WaitedTextTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly Guid EDITOR = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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
        await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and", Over = WaitedOver(read, 1), Turn = TurnOf(2) });

        SavedDescription again = await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read, 1), Turn = TurnOf(3) });

        Assert.Equal("Draw and ink", again.Description);
    }

    [Fact]
    public async Task A_change_by_nobodys_editor_is_not_taken_for_the_writers_own_save()
    {
        int read = (await DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw", Turn = TurnOf(1) })).Version;
        await _colleague.Tasks.AddToTaskDescriptionAsync(new TaskDescriptionAdditionForm { TaskId = _task, Markdown = "with care" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile, () => DescribeAsync(_writer, new TaskDescriptionForm { TaskId = _task, Description = "Draw and ink", Over = WaitedOver(read, 1), Turn = TurnOf(2) }));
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
    public async Task A_goals_description_that_waited_is_refused_too()
    {
        long goal = await Goals(_writer).CreateGoalAsync(new NewGoalForm { Name = "Double installs", TeamId = _art, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1) }, Ct);
        SavedDescription read = await Goals(_writer).DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = "Installs" }, Ct);
        await Goals(_colleague).DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = "Installs on phones" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChangedMeanwhile,
            () => Goals(_writer).DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = "All installs", Over = WaitedOver(read.Version) }, Ct));
    }

    private static WrittenOver WaitedOver(int version, int number = 0) => new() { Version = version, Number = number };

    private IProjectOverviewService Overviews(TestWorkspace.Member member) => _workspace.Server.Api<IProjectOverviewService>(member.Browser);

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);

    private static SaveTurn TurnOf(int number) => new() { EditorId = EDITOR, Number = number };

    private static Task<SavedDescription> DescribeAsync(TestWorkspace.Member writer, TaskDescriptionForm form) => writer.Tasks.DescribeTaskAsync(form, Ct);
}
