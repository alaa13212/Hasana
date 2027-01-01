using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>What one change that concerns a person in several ways puts in their Inbox.</summary>
public sealed class OneRowPerTaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;
    private long _sketch;

    /// <summary>Mona leads Art, where Huda works, and owns a project of it with a task.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
        (Team art, Person mona, Person huda) = await _workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            return (
                artTeam,
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Lead)),
                seed.Person("Huda Karim", (artTeam, TeamRole.Member)));
        });
        _art = art.Id;
        _mona = _workspace.MemberFor(mona);
        _huda = _workspace.MemberFor(huda);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _sketch = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Handing_a_task_to_a_person_its_new_note_mentions_gives_them_one_row_in_Assigned_to_me()
    {
        await using McpClient agent = await OpenAgentAsync(_mona);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _sketch, description = Mention(_huda), assigneeId = _huda.Id } });

        Assert.Equal([(InboxQueue.AssignedToMe, NoticeKind.Assigned, _sketch)], await RowsAsync(_huda));
    }

    [Fact]
    public async Task A_change_refused_after_it_mentioned_a_person_tells_them_nothing_then_or_later()
    {
        await using McpClient agent = await OpenAgentAsync(_mona);

        object update = new { taskId = _sketch, description = Mention(_huda), assigneeId = _huda.Id, addRelatedTaskIds = new[] { TestWorkspace.UNKNOWN_ID } };
        CallToolResult refused = await agent.CallToolAsync("update_task", new Dictionary<string, object?> { ["update"] = update }, cancellationToken: Ct);
        Assert.True(refused.IsError);
        await _mona.AssignAsync(await _mona.QuickAddAsync(_project, "Ink the hero"), _huda.Id);

        Assert.Equal([NoticeKind.Assigned], (await RowsAsync(_huda)).Select(row => row.Kind));
    }

    [Fact]
    public async Task A_question_that_mentions_the_Requester_reaches_them_as_the_question_and_its_answer_reaches_a_mentioned_asker_once()
    {
        long asked = await RequestAsync("Ink the hero");

        await _workspace.Server.Api<IIntakeService>(_mona.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = asked, Question = $"Which hero, {Mention(_huda)}?" }, Ct);
        Assert.Equal([(InboxQueue.WaitingOnOthers, NoticeKind.QuestionAsked, asked)], await RowsAsync(_huda));

        await _workspace.Server.Api<ICommentService>(_huda.Browser).AddCommentAsync(new NewCommentForm { TaskId = asked, Body = $"The tall one, {Mention(_mona)}" }, Ct);
        Assert.Equal([(InboxQueue.TeamIntake, NoticeKind.LandedInIntake, asked), (InboxQueue.Activity, NoticeKind.MentionedYou, asked)], await RowsAsync(_mona));
    }

    [Fact]
    public async Task What_happens_later_is_news_and_gets_its_own_row()
    {
        await _mona.AssignAsync(_sketch, _huda.Id);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(5));
        await _mona.RequestApprovalAsync(_sketch, _huda);

        Assert.Equal([(InboxQueue.AssignedToMe, NoticeKind.Assigned, _sketch), (InboxQueue.ReviewsForMe, NoticeKind.ReviewRequested, _sketch)], await RowsAsync(_huda));
    }

    [Fact]
    public async Task One_change_that_touches_several_tasks_gives_a_row_for_each()
    {
        long ink = await AssignedAsync("Ink the hero");
        long colour = await AssignedAsync("Colour the hero");
        await BlockAsync(ink);
        await BlockAsync(colour);
        await ArchiveAllAsync(_huda);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _sketch, Status = WorkStatus.Done }, Ct);

        Assert.Equal([(InboxQueue.WaitingOnOthers, NoticeKind.BlockingTaskCompleted, ink), (InboxQueue.WaitingOnOthers, NoticeKind.BlockingTaskCompleted, colour)], await RowsAsync(_huda));
    }

    [Fact]
    public async Task Nobody_gets_a_row_for_a_task_they_may_not_read_however_often_a_change_names_them()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        long sound = await _workspace.CreateTeamAsync("Sound");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = sound, PersonId = lina.Id, Role = TeamRole.Lead }, Ct);
        long secret = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Layoffs", (_art, ItemVisibility.Private)), "Draft the letter");

        await _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = secret, Body = $"[Engineering](hasana:team/{engineering}) [Sound](hasana:team/{sound})" }, Ct);

        Assert.Empty(await RowsAsync(lina));
        Assert.All(await _workspace.Server.Api<IInboxService>(lina.Browser).GetQueuesAsync(Ct), queue => Assert.Equal(0, queue.NewCount));
    }

    private static string Mention(TestWorkspace.Member member) => $"[@x](hasana:person/{member.Id})";

    private async Task<McpClient> OpenAgentAsync(TestWorkspace.Member member) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(member.Browser)).AccessToken);

    /// <summary>A task Huda asks Art for, which waits in its Intake.</summary>
    private async Task<long> RequestAsync(string name)
    {
        long task = await _huda.QuickAddAsync(_project, name);
        await _huda.AssignTeamAsync(task, _art);
        return task;
    }

    private async Task<long> AssignedAsync(string name)
    {
        long task = await _mona.QuickAddAsync(_project, name);
        await _mona.AssignAsync(task, _huda.Id);
        return task;
    }

    /// <summary>Makes the task wait on the project's first one.</summary>
    private Task<DateChangeResult> BlockAsync(long taskId, bool isHeld = false) =>
        _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(
            new DependencyForm { TaskId = taskId, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, IsNoticeHeld = isHeld }, Ct);

    private async Task ArchiveAllAsync(TestWorkspace.Member member)
    {
        IInboxService inbox = _workspace.Server.Api<IInboxService>(member.Browser);
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
        {
            foreach (InboxItemView item in await inbox.GetItemsAsync(queue, Ct))
                await inbox.ArchiveAsync(item.Id);
        }
    }

    /// <summary>The rows about tasks in the member's Inbox, queue by queue, the tasks of each in the order they were made.</summary>
    private async Task<IReadOnlyList<(InboxQueue Queue, NoticeKind Kind, long TaskId)>> RowsAsync(TestWorkspace.Member member)
    {
        List<(InboxQueue Queue, NoticeKind Kind, long TaskId)> rows = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
        {
            IReadOnlyList<InboxItemView> items = await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);
            rows.AddRange(items.Where(item => item.TaskId is not null).OrderBy(item => item.TaskId).Select(item => (queue, item.Kind, item.TaskId!.Value)));
        }

        return rows;
    }
}
