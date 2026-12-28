using Hasana.Application.Drafts;
using Hasana.Application.Goals;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Drafts;
using Hasana.Domain.Goals;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Drafts of Status updates, of comments on them and of the words of Verdicts, which stand beside the drafts of comments on tasks.</summary>
public sealed class PlacedDraftTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _task;

    /// <summary>Mona works in Art, which Sami leads and whose public project holds a task; Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        ArtTeamCast cast = await ArtTeamCast.StartAsync(postgres);
        (_workspace, _mona, _sami, _omar) = (cast.Workspace, cast.Mona, cast.Sami, cast.Omar);
        (_art, _project) = (cast.ArtId, cast.ProjectId);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_half_written_Status_update_is_there_on_another_device_for_its_author_alone()
    {
        DraftPlace place = DraftPlace.OfStatusUpdate(_project);
        SaveDraftForm form = new()
        {
            Place = place,
            Text = "- Rig done",
            Update = new DraftUpdateForm { Value = StatusUpdateValue.AtRisk, Title = "Week one", NextSteps = $"Ask [@Sami](hasana:person/{_sami.Id})" },
        };

        long version = await Drafts(_mona).SaveDraftAsync(form, Ct);

        TestWorkspace.Member elsewhere = _mona with { Browser = _workspace.Server.CreateSessionBrowser(_mona.Id) };
        DraftView draft = (await ReadAsync(elsewhere, place))!;
        Assert.Equal((version, "- Rig done"), (draft.Version, draft.Text));
        Assert.Equal(new DraftUpdateView(StatusUpdateValue.AtRisk, null, "Week one", $"Ask [@Sami Nasser](hasana:person/{_sami.Id})"), draft.Update);
        DraftSummary listed = Assert.Single(await ListAsync(_mona));
        Assert.Equal((place, "Spring release", "Week one", StatusUpdateValue.AtRisk), (listed.Place, listed.ItemName, listed.Excerpt, listed.Value!.Value));
        Assert.Null(await ReadAsync(_sami, place));
        Assert.Empty(await ListAsync(_sami));
        Assert.Null((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).Latest);
    }

    [Fact]
    public async Task A_picked_status_alone_is_a_draft_and_an_emptied_one_is_none()
    {
        DraftPlace place = DraftPlace.OfStatusUpdate(_project);
        long version = await Drafts(_mona).SaveDraftAsync(new SaveDraftForm { Place = place, Update = new DraftUpdateForm { Value = StatusUpdateValue.OnHold } }, Ct);

        Assert.Equal(StatusUpdateValue.OnHold, Assert.Single(await ListAsync(_mona)).Value);

        Assert.Equal(0, await Drafts(_mona).SaveDraftAsync(new SaveDraftForm { Place = place, Update = new DraftUpdateForm(), BaseVersion = version }, Ct));
        Assert.Empty(await ListAsync(_mona));
    }

    [Fact]
    public async Task A_status_said_in_place_leaves_a_half_written_update()
    {
        await SaveAsync(_mona, (DraftPlace.OfStatusUpdate(_project), "Half"));

        await Updates(_mona).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.AtRisk, Title = "Status on 1 Dec", ShouldKeepDraft = true }, Ct);

        Assert.Single(await ListAsync(_mona));
    }

    [Fact]
    public async Task Posting_a_Status_update_takes_its_draft_and_leaves_the_others()
    {
        await SaveAsync(_mona, (DraftPlace.OfStatusUpdate(_project), "Half"));
        await SaveAsync(_sami, (DraftPlace.OfStatusUpdate(_project), "By Sami"));
        await SaveAsync(_mona, (DraftPlace.OfComment(_task), "A comment"));

        await PostUpdateAsync(_mona);

        Assert.Equal(DraftPlace.OfComment(_task), Assert.Single(await ListAsync(_mona)).Place);
        Assert.Single(await ListAsync(_sami));
    }

    [Fact]
    public async Task A_goals_Status_update_keeps_a_draft_until_it_is_posted()
    {
        long goal = await AddGoalAsync();
        DraftPlace place = DraftPlace.OfGoalStatusUpdate(goal);
        await Drafts(_sami).SaveDraftAsync(new SaveDraftForm { Place = place, Text = "Ahead", Update = new DraftUpdateForm { GoalStatus = GoalStatus.OnTrack } }, Ct);

        Assert.Equal(GoalStatus.OnTrack, (await ReadAsync(_sami, place))!.Update!.GoalStatus);
        DraftSummary listed = Assert.Single(await ListAsync(_sami));
        Assert.Equal((place, "Enter Egypt", "Ahead", GoalStatus.OnTrack), (listed.Place, listed.ItemName, listed.Excerpt, listed.GoalStatus!.Value));

        await _workspace.Server.Api<IGoalStatusUpdateService>(_sami.Browser).PostAsync(new NewGoalStatusUpdateForm { GoalId = goal, Value = GoalStatus.OnTrack, Title = "Week one" }, Ct);

        Assert.Empty(await ListAsync(_sami));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Changing_a_draft_on_a_goal_does_not_hold_the_goal_while_it_waits_for_its_author(bool isDiscarded)
    {
        long goal = await AddGoalAsync();
        DraftPlace place = DraftPlace.OfGoalStatusUpdate(goal);
        await SaveAsync(_sami, (place, "Ahead"));
        RivalChange adding = new($"SELECT 1 FROM people WHERE id = {_sami.Id} FOR NO KEY UPDATE",
            db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM goals WHERE id = {goal} FOR NO KEY UPDATE NOWAIT", Ct));

        await adding.GoFirstAsync(_workspace.Server, () => isDiscarded
            ? Drafts(_sami).DiscardDraftAsync(place, Ct)
            : Drafts(_sami).SaveDraftAsync(new SaveDraftForm { Place = place, Text = "Behind", BaseVersion = 1 }, Ct));

        Assert.Equal(isDiscarded ? null : "Behind", (await ReadAsync(_sami, place))?.Text);
    }

    [Fact]
    public async Task A_comment_on_a_Status_update_keeps_a_draft_until_it_is_posted()
    {
        long update = await PostUpdateAsync(_mona);
        DraftPlace place = DraftPlace.OfStatusUpdateComment(update);
        await SaveAsync(_omar, (place, "Who has it?"));

        DraftSummary listed = Assert.Single(await ListAsync(_omar));
        Assert.Equal((place, "Spring release", "Week one", "Who has it?", _project), (listed.Place, listed.ItemName, listed.PartName, listed.Excerpt, listed.ProjectId!.Value));
        Assert.Equal("Who has it?", (await ReadAsync(_omar, place))!.Text);

        await _workspace.Server.Api<IStatusUpdateCommentService>(_omar.Browser).AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = "Who has it?" }, Ct);

        Assert.Empty(await ListAsync(_omar));
    }

    [Fact]
    public async Task The_words_of_a_Verdict_keep_a_draft_until_the_Verdict_is_given()
    {
        long deliverable = await AskReviewAsync();
        DraftPlace place = DraftPlace.OfVerdict(deliverable);
        await SaveAsync(_sami, (place, "The hand is **too** big"));

        DraftSummary listed = Assert.Single(await ListAsync(_sami));
        Assert.Equal((place, "Sketch the hero", "The hand is too big", _task), (listed.Place, listed.ItemName, listed.Excerpt, listed.TaskId!.Value));
        Assert.Equal("The hand is **too** big", (await ReadAsync(_sami, place))!.Text);

        await _sami.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = deliverable, Round = 1, Verdict = Verdict.Approve }, Ct);

        Assert.Empty(await ListAsync(_sami));
    }

    [Fact]
    public async Task A_deliverable_tells_its_reviewer_alone_of_the_words_left_there_and_they_read_formatted_once_the_round_is_over()
    {
        long deliverable = await AskReviewAsync();
        await SaveAsync(_sami, (DraftPlace.OfVerdict(deliverable), "The hand is **too** big"));

        await _mona.Reviews.CancelRequestAsync(_task, Ct);

        DeliverableView left = await ReadDeliverableAsync(_sami);
        Assert.Equal((false, true), (left.CanAnswer, left.HasDraft));
        Assert.False((await ReadDeliverableAsync(_mona)).HasDraft);
        Assert.Contains("<strong>too</strong>", (await ReadAsync(_sami, DraftPlace.OfVerdict(deliverable)))!.Html, StringComparison.Ordinal);

        await Drafts(_sami).DiscardDraftAsync(DraftPlace.OfVerdict(deliverable), Ct);

        Assert.False((await ReadDeliverableAsync(_sami)).HasDraft);
    }

    [Fact]
    public async Task The_draft_of_a_Status_update_reads_formatted_in_both_its_texts()
    {
        DraftPlace place = DraftPlace.OfStatusUpdate(_project);
        await Drafts(_mona).SaveDraftAsync(new SaveDraftForm { Place = place, Text = "**Rig** done", Update = new DraftUpdateForm { NextSteps = "*Skin* it" } }, Ct);

        DraftView draft = (await ReadAsync(_mona, place))!;

        Assert.Contains("<strong>Rig</strong>", draft.Html, StringComparison.Ordinal);
        Assert.Contains("<em>Skin</em>", draft.NextStepsHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_draft_goes_with_the_Status_update_it_comments_on()
    {
        long update = await PostUpdateAsync(_mona);
        await SaveAsync(_omar, (DraftPlace.OfStatusUpdateComment(update), "Who has it?"));

        await Updates(_mona).DeleteAsync(update, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal(0, await db.Drafts.IgnoreQueryFilters().CountAsync(Ct));
    }

    [Fact]
    public async Task Drafts_of_what_can_no_longer_be_read_show_nowhere()
    {
        long update = await PostUpdateAsync(_mona);
        long deliverable = await AskReviewAsync();
        DraftPlace[] places = [DraftPlace.OfStatusUpdate(_project), DraftPlace.OfStatusUpdateComment(update), DraftPlace.OfVerdict(deliverable)];
        foreach (DraftPlace place in places)
            await SaveAsync(_omar, (place, "Mine"));

        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct);

        Assert.Empty(await ListAsync(_omar));
        Refusal[] refusals = [Refusal.UnknownProject, Refusal.UnknownStatusUpdate, Refusal.UnknownDeliverable];
        foreach ((DraftPlace place, Refusal refusal) in places.Zip(refusals))
        {
            Assert.Null(await ReadAsync(_omar, place));
            await TestWorkspace.AssertRefusedAsync(refusal, () => SaveAsync(_omar, (place, "More")));
        }
    }

    [Fact]
    public async Task A_draft_of_an_unknown_goal_is_refused_and_of_a_deleted_project_hidden()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => SaveAsync(_mona, (DraftPlace.OfGoalStatusUpdate(TestWorkspace.UNKNOWN_ID), "Ahead")));
        await SaveAsync(_mona, (DraftPlace.OfStatusUpdate(_project), "Half"));

        await _workspace.Server.Api<Application.Deletion.IDeletionService>(_workspace.Admin.Browser).DeleteProjectAsync(_project, Ct);

        Assert.Empty(await ListAsync(_mona));
        Assert.Null(await ReadAsync(_mona, DraftPlace.OfStatusUpdate(_project)));
    }

    [Fact]
    public async Task A_draft_can_be_thrown_away_wherever_it_belongs()
    {
        long goal = await AddGoalAsync();
        long update = await PostUpdateAsync(_mona);
        long deliverable = await AskReviewAsync();
        DraftPlace[] places = [DraftPlace.OfStatusUpdate(_project), DraftPlace.OfGoalStatusUpdate(goal), DraftPlace.OfStatusUpdateComment(update), DraftPlace.OfVerdict(deliverable)];
        foreach (DraftPlace place in places)
        {
            long version = await SaveAsync(_sami, (place, "Mine"));

            await Drafts(_sami).DiscardDraftAsync(place, Ct);

            Assert.Null(await ReadAsync(_sami, place));
            await TestWorkspace.AssertRefusedAsync(Refusal.DraftGone, () => Drafts(_sami).SaveDraftAsync(new SaveDraftForm { Place = place, Text = "Late", BaseVersion = version }, Ct));
        }
    }

    [Fact]
    public async Task A_draft_too_long_to_post_is_refused_as_the_post_would_be()
    {
        long update = await PostUpdateAsync(_mona);
        long deliverable = await AskReviewAsync();
        string text = new('x', TaskItem.MAX_DESCRIPTION_LENGTH + 1);
        SaveDraftForm titled = new() { Place = DraftPlace.OfStatusUpdate(_project), Update = new DraftUpdateForm { Title = new string('x', DisplayName.MAX_LENGTH + 1) } };

        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateTextTooLong, () => SaveAsync(_mona, (DraftPlace.OfStatusUpdate(_project), text)));
        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateTitleTooLong, () => Drafts(_mona).SaveDraftAsync(titled, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.CommentTooLong, () => SaveAsync(_mona, (DraftPlace.OfStatusUpdateComment(update), text)));
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictCommentTooLong, () => SaveAsync(_mona, (DraftPlace.OfVerdict(deliverable), text)));
    }

    private IDraftService Drafts(TestWorkspace.Member member) => _workspace.Server.Api<IDraftService>(member.Browser);

    private IStatusUpdateService Updates(TestWorkspace.Member member) => _workspace.Server.Api<IStatusUpdateService>(member.Browser);

    private Task<long> SaveAsync(TestWorkspace.Member member, (DraftPlace Place, string Text) draft) => Drafts(member).SaveDraftAsync(new SaveDraftForm { Place = draft.Place, Text = draft.Text }, Ct);

    private async Task<DraftView?> ReadAsync(TestWorkspace.Member member, DraftPlace place) => (await Drafts(member).GetDraftAsync(place, Ct)).Draft;

    private Task<IReadOnlyList<DraftSummary>> ListAsync(TestWorkspace.Member member) => Drafts(member).GetMyDraftsAsync(Ct);

    private Task<long> PostUpdateAsync(TestWorkspace.Member member) =>
        Updates(member).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);

    private Task<long> AddGoalAsync() => _workspace.Server.Api<IGoalService>(_sami.Browser).CreateGoalAsync(
        new NewGoalForm { Name = "Enter Egypt", TeamId = _art, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1) }, Ct);

    /// <summary>Asks Sami to approve the task and answers the id of its deliverable.</summary>
    private async Task<long> AskReviewAsync()
    {
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_sami.Id] }] }, Ct);
        return (await ReadDeliverableAsync(_mona)).Id;
    }

    private async Task<DeliverableView> ReadDeliverableAsync(TestWorkspace.Member member) => Assert.Single((await member.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables);
}
