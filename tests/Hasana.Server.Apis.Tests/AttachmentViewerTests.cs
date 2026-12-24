using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>The run of files the Attachment viewer moves through from the one opened.</summary>
public sealed class AttachmentViewerTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", (art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_run_of_a_task_holds_the_files_on_it_its_comments_and_every_round_oldest_first_without_links_or_unposted_ones()
    {
        long first = await UploadAsync(_mona, OnTask());
        long posted = await UploadAsync(_sara, ForComment());
        await PostAsync(_sara, posted);
        await Files(_mona).AddLinkAsync(new NewLinkForm { Place = OnTask(), Url = "https://drive.example/hero" }, Ct);
        long firstRound = await UploadAsync(_mona, await AskReviewAsync());
        await AnswerAsync(Verdict.RequestChanges);
        long secondRound = await UploadAsync(_mona, await AskReviewAsync());
        long unposted = await UploadAsync(_sara, ForComment());
        long last = await UploadAsync(_mona, OnTask());

        foreach (long opened in new[] { first, posted, firstRound, last })
        {
            AttachmentRun run = await Files(_sara).GetRunAsync(opened, Ct);
            Assert.Equal([first, posted, firstRound, secondRound, last], run.Files.Select(file => file.Id));
            Assert.Equal((_task, null, null, false), (run.TaskId, run.ProjectId, run.RecordedDecisionId, run.IsUnposted));
        }

        AttachmentRun alone = await Files(_sara).GetRunAsync(unposted, Ct);
        Assert.Equal((unposted, true), (Assert.Single(alone.Files).Id, alone.IsUnposted));
        await AssertUnknownAsync(_mona, unposted);
    }

    [Fact]
    public async Task Files_on_the_rounds_of_a_Decision_request_are_in_the_run_of_the_task()
    {
        long first = await UploadAsync(_mona, OnTask());
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, DeciderId = _sara.Id, Question = "Which hero?" }, Ct);
        DecisionRequestView asked = Assert.Single((await _mona.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!);

        long options = await UploadAsync(_mona, new AttachmentPlace { TaskId = _task, DecisionRequestId = asked.Id, Round = asked.Rounds[^1].Number });

        Assert.Equal([first, options], (await Files(_sara).GetRunAsync(options, Ct)).Files.Select(file => file.Id));
    }

    [Fact]
    public async Task Key_resources_and_the_files_of_each_Recorded_decision_are_runs_of_their_own()
    {
        long decision = await RecordAsync("Use the blue hero");
        long other = await RecordAsync("Drop the villain");
        await UploadAsync(_mona, OnTask());
        long brief = await UploadAsync(_mona, new AttachmentPlace { ProjectId = _project });
        long plan = await UploadAsync(_mona, new AttachmentPlace { ProjectId = _project });
        long minutes = await UploadAsync(_mona, new AttachmentPlace { ProjectId = _project, RecordedDecisionId = decision });
        await UploadAsync(_mona, new AttachmentPlace { ProjectId = _project, RecordedDecisionId = other });

        AttachmentRun resources = await Files(_sara).GetRunAsync(plan, Ct);
        AttachmentRun decided = await Files(_sara).GetRunAsync(minutes, Ct);

        Assert.Equal([brief, plan], resources.Files.Select(file => file.Id));
        Assert.Equal((null, _project, null), (resources.TaskId, resources.ProjectId, resources.RecordedDecisionId));
        Assert.Equal([minutes], decided.Files.Select(file => file.Id));
        Assert.Equal((null, _project, decision), (decided.TaskId, decided.ProjectId, decided.RecordedDecisionId));
        await AssertUnknownAsync(_omar, brief);
        await AssertUnknownAsync(_omar, minutes);
    }

    [Fact]
    public async Task A_file_out_of_reach_removed_on_a_deleted_comment_or_only_a_link_opens_no_run_and_leaves_its_task()
    {
        long kept = await UploadAsync(_mona, OnTask());
        long removed = await UploadAsync(_mona, OnTask());
        long posted = await UploadAsync(_sara, ForComment());
        long comment = await PostAsync(_sara, posted);
        long link = await Files(_mona).AddLinkAsync(new NewLinkForm { Place = OnTask(), Url = "https://drive.example/hero" }, Ct);
        await AssertUnknownAsync(_omar, kept);

        await Files(_mona).RemoveAsync(removed, Ct);
        await _workspace.Server.Api<ICommentService>(_sara.Browser).DeleteCommentAsync(comment, Ct);

        foreach (long gone in new[] { removed, posted, link, TestWorkspace.UNKNOWN_ID })
            await AssertUnknownAsync(_mona, gone);

        Assert.Equal([kept], (await Files(_mona).GetRunAsync(kept, Ct)).Files.Select(file => file.Id));
    }

    private AttachmentPlace OnTask() => new() { TaskId = _task };

    private AttachmentPlace ForComment() => new() { TaskId = _task, IsForComment = true };

    private IAttachmentService Files(TestWorkspace.Member member) => _workspace.Server.Api<IAttachmentService>(member.Browser);

    private Task<long> UploadAsync(TestWorkspace.Member member, AttachmentPlace place) => new AttachmentCalls(_workspace, member).UploadAsync(place, "hero.png");

    private Task AssertUnknownAsync(TestWorkspace.Member member, long attachmentId) =>
        TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(member).GetRunAsync(attachmentId, Ct));

    private Task<long> PostAsync(TestWorkspace.Member member, long draft) =>
        _workspace.Server.Api<ICommentService>(member.Browser).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "Here", AttachmentIds = [draft] }, Ct);

    private Task<long> RecordAsync(string what) =>
        _workspace.Server.Api<IRecordedDecisionService>(_mona.Browser).RecordAsync(
            new RecordDecisionForm { ProjectId = _project, What = what, DecidedOn = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime).AddDays(-1) }, Ct);

    /// <summary>Asks Sara for a round of the task's review; where its files go.</summary>
    private async Task<AttachmentPlace> AskReviewAsync()
    {
        DeliverableView? asked = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Review?.Deliverables.Single();
        if (asked is null)
            await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_sara.Id] }] }, Ct);
        else
            await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = asked.Id }, Ct);

        DeliverableView asking = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables.Single();
        return new AttachmentPlace { TaskId = _task, DeliverableId = asking.Id, Round = asking.Rounds[^1].Number };
    }

    private async Task AnswerAsync(Verdict verdict)
    {
        DeliverableView asked = (await _sara.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables.Single();
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = asked.Id, Round = asked.Rounds[^1].Number, Verdict = verdict, Comment = "Again" }, Ct);
    }
}
