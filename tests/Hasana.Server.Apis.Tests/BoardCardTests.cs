using Hasana.Application.Decisions;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the cards of a project's Board and of a Person page say of a review and of whose move a task is.</summary>
public sealed class BoardCardTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtAndEngineeringCast _cast = null!;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAsync(postgres));
        foreach (TestWorkspace.Member reviewer in new[] { _cast.Lina, _cast.Omar })
            await _cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _cast.ArtId, PersonId = reviewer.Id, Role = TeamRole.Member }, Ct);

        _task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        await _cast.Mona.AssignAsync(_task, _cast.Mona.Id);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_card_counts_the_approved_deliverables_that_are_not_optional_until_the_task_closes()
    {
        Assert.Equal(default, (await CardAsync(_cast.Mona)).ReviewProgress);
        await RequestAsync(Asked("Code", _cast.Lina), Asked("Video", _cast.Lina), new DeliverableForm { Name = "Notes", IsOptional = true, ReviewerIds = [_cast.Lina.Id] });
        Assert.Equal(new ReviewProgress(0, 2), (await CardAsync(_cast.Mona)).ReviewProgress);

        await AnswerAsync(_cast.Lina, (2, Verdict.Approve));
        Assert.Equal(new ReviewProgress(0, 2), (await CardAsync(_cast.Mona)).ReviewProgress);
        await AnswerAsync(_cast.Lina, (0, Verdict.Approve));
        Assert.Equal(new ReviewProgress(1, 2), (await CardAsync(_cast.Mona)).ReviewProgress);
        await AnswerAsync(_cast.Lina, (1, Verdict.RequestChanges));

        TaskRow sentBack = await CardAsync(_cast.Mona);
        Assert.Equal((WorkStatus.ChangesRequested, new ReviewProgress(1, 2)), (sentBack.Status, sentBack.ReviewProgress));
        Assert.Equal(sentBack.ReviewProgress, (await PersonCardAsync(_cast.Omar)).ReviewProgress);
        Assert.Equal(sentBack.ReviewProgress, (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).ReviewProgress);

        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables[1].Id }, Ct);
        await AnswerAsync(_cast.Lina, (1, Verdict.Approve));
        TaskRow approved = await CardAsync(_cast.Mona);
        Assert.Equal((WorkStatus.Approved, default(ReviewProgress), false), (approved.Status, approved.ReviewProgress, approved.IsYourMove));
    }

    [Fact]
    public async Task A_cancelled_review_is_counted_no_more()
    {
        await RequestAsync(Asked("Code", _cast.Lina), Asked("Video", _cast.Lina));
        await AnswerAsync(_cast.Lina, (0, Verdict.Approve));

        await _cast.Mona.Reviews.CancelRequestAsync(_task, Ct);

        Assert.Equal(default, (await CardAsync(_cast.Mona)).ReviewProgress);
    }

    [Fact]
    public async Task A_task_is_the_move_of_a_reviewer_until_their_verdict_and_never_of_its_assignee()
    {
        await AssertMoveOfAsync();
        await RequestAsync(Asked("Code", _cast.Lina), Asked("Video", _cast.Omar));
        await AssertMoveOfAsync(_cast.Lina, _cast.Omar);

        await AnswerAsync(_cast.Lina, (0, Verdict.Approve));
        await AssertMoveOfAsync(_cast.Omar);

        await AnswerAsync(_cast.Omar, (1, Verdict.RequestChanges));
        await AssertMoveOfAsync();
    }

    [Fact]
    public async Task What_is_asked_of_a_team_is_the_move_of_who_routes_it_then_of_who_it_is_routed_to()
    {
        await RequestAsync(new DeliverableForm { Name = "Code", TeamId = _cast.EngineeringId });
        await AssertMoveOfAsync(_cast.Lina);

        long deliverable = (await _cast.Lina.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables[0].Id;
        await _cast.Lina.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = deliverable, TargetId = _cast.Omar.Id }, Ct);

        await AssertMoveOfAsync(_cast.Omar);
    }

    [Fact]
    public async Task A_decision_asked_is_the_move_of_its_decider()
    {
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm
        {
            TaskId = _task,
            Question = "Which style?",
            DeciderId = _cast.Omar.Id,
            Options = [new DecisionOptionForm { Name = "Flat" }, new DecisionOptionForm { Name = "Painted" }],
        }, Ct);

        await AssertMoveOfAsync(_cast.Omar);
    }

    [Fact]
    public async Task A_task_in_an_Intake_is_the_move_of_its_triagers_but_not_while_its_Requester_is_asked()
    {
        long waiting = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Light the set");
        await _cast.Mona.AssignTeamAsync(waiting, _cast.EngineeringId);
        Assert.Equal((false, true, false), await MovesAsync());

        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Lina.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = waiting, Question = "Which size?" }, Ct);
        Assert.Equal((false, false, false), await MovesAsync());

        async Task<(bool Mona, bool Lina, bool Omar)> MovesAsync() =>
            ((await CardAsync(_cast.Mona, waiting)).IsYourMove, (await CardAsync(_cast.Lina, waiting)).IsYourMove, (await CardAsync(_cast.Omar, waiting)).IsYourMove);
    }

    /// <summary>Checks that the task is the move of <paramref name="expected" /> alone, on the Board and on its assignee's page.</summary>
    private async Task AssertMoveOfAsync(params TestWorkspace.Member[] expected)
    {
        foreach (TestWorkspace.Member reader in new[] { _cast.Mona, _cast.Lina, _cast.Omar })
        {
            bool isMove = expected.Contains(reader);
            Assert.Equal((isMove, isMove), ((await CardAsync(reader)).IsYourMove, (await PersonCardAsync(reader)).IsYourMove));
        }
    }

    private Task<TaskRow> CardAsync(TestWorkspace.Member reader) => CardAsync(reader, _task);

    private async Task<TaskRow> CardAsync(TestWorkspace.Member reader, long taskId) =>
        (await reader.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId, Layout = ViewLayout.Board }, Ct)).Sections.SelectMany(section => section.Tasks).Single(row => row.Id == taskId);

    private async Task<TaskRow> PersonCardAsync(TestWorkspace.Member reader) =>
        (await _cast.Workspace.Server.Api<IPersonPageService>(reader.Browser).GetPageAsync(new PersonPageQuery { PersonId = _cast.Mona.Id }, Ct)).Groups.SelectMany(group => group.Rows).Single(row => row.Task.Id == _task).Task;

    private Task RequestAsync(params DeliverableForm[] deliverables) =>
        _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = deliverables.ToList() }, Ct);

    private static DeliverableForm Asked(string name, TestWorkspace.Member reviewer) => new() { Name = name, ReviewerIds = [reviewer.Id] };

    private async Task AnswerAsync(TestWorkspace.Member reviewer, (int Index, Verdict Verdict) answer)
    {
        (int index, Verdict verdict) = answer;
        DeliverableView deliverable = (await reviewer.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables[index];
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = verdict, Comment = verdict == Verdict.Approve ? string.Empty : "Too dark" }, Ct);
    }
}
