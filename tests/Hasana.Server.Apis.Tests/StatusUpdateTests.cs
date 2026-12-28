using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class StatusUpdateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _guest = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _project;
    private long _private;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_studio, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (_art, TeamRole.Lead));
        _guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _private = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_works_on_the_team_s_projects_posts_edits_and_deletes_and_every_reader_reads()
    {
        long first = await PostAsync(_mona, new Post(_project, "Kick-off"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long second = await PostAsync(_lina, new Post(_project, "Week two"));

        StatusUpdateList seen = await Updates(_omar).GetStatusUpdatesAsync(_project, Ct);

        Assert.False(seen.CanPost);
        Assert.Equal((second, "Week two", StatusUpdateValue.OnTrack, "Lina Farouk"), (seen.Latest!.Summary.Id, seen.Latest.Summary.Title, seen.Latest.Summary.Value, seen.Latest.Summary.Author!.Name));
        Assert.Contains("<strong>Drafts</strong>", seen.Latest.CurrentProgressHtml);
        Assert.Equal(string.Empty, seen.Latest.CurrentProgress);
        Assert.Equal([first], seen.Earlier.Select(update => update.Id));

        foreach (TestWorkspace.Member outsider in new[] { _omar, _guest })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => PostAsync(outsider, new Post(_project, "Mine")));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Updates(outsider).EditAsync(Edit(first, "Mine"), Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Updates(outsider).DeleteAsync(first, Ct));
        }

        await Updates(_sami).DeleteAsync(first, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => Updates(_mona).GetStatusUpdateAsync(first, Ct));
        Assert.Empty((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).Earlier);
    }

    [Fact]
    public async Task A_Private_project_s_updates_are_nothing_to_who_may_not_read_it()
    {
        long update = await PostAsync(_mona, new Post(_private, "Quiet"));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Updates(_omar).GetStatusUpdatesAsync(_private, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Updates(_omar).GetProgressAsync(_private, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => PostAsync(_omar, new Post(_private, "Mine")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => Updates(_omar).GetStatusUpdateAsync(update, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => Updates(_omar).EditAsync(Edit(update, "Mine"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => Updates(_omar).DeleteAsync(update, Ct));
    }

    [Fact]
    public async Task A_Backlog_posts_none_and_an_update_needs_a_value_and_a_title()
    {
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);

        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateNeedsDeliveryProject, () => PostAsync(_mona, new Post(backlog, "No")));
        Assert.False((await Updates(_mona).GetStatusUpdatesAsync(backlog, Ct)).CanPost);
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingStatusUpdateTitle, () => PostAsync(_mona, new Post(_project, "  ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingStatusUpdateValue,
            () => Updates(_mona).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Title = "Week" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdateValue,
            () => Updates(_mona).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Title = "Week", Value = (StatusUpdateValue)99 }, Ct));
    }

    [Fact]
    public async Task The_snapshot_counts_top_tasks_completed_and_late_and_an_edit_keeps_it_and_the_date()
    {
        DateOnly soon = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime).AddDays(1);
        long late = await CreateTaskAsync("Poster");
        await _mona.AssignAsync(late, _mona.Id);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(late, soon), Ct);
        long done = await CreateTaskAsync("Flyer");
        await _mona.AssignAsync(done, _mona.Id);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(done, soon), Ct);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        await CreateTaskAsync("Banner");
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(3));
        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = late, Name = "Crop" }, Ct);

        ProgressSnapshot expected = new(TaskCount: 3, CompletedTaskCount: 1, MilestoneCount: 0, ReachedMilestoneCount: 0, LateTaskCount: 1);
        Assert.Equal(expected, await Updates(_mona).GetProgressAsync(_project, Ct));
        long update = await PostAsync(_mona, new Post(_project, "Week one"));
        StatusUpdateSummary posted = (await Updates(_mona).GetStatusUpdateAsync(update, Ct)).Summary;
        await CreateTaskAsync("Sticker");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(10));

        await Updates(_sami).EditAsync(new StatusUpdateEditForm { StatusUpdateId = update, Previous = await SeenAsync(update), Value = StatusUpdateValue.AtRisk, Title = "Week one", CurrentProgress = "Slower." }, Ct);

        StatusUpdateView edited = await Updates(_mona).GetStatusUpdateAsync(update, Ct);
        Assert.Equal(expected, edited.Progress);
        Assert.Equal((StatusUpdateValue.AtRisk, true, posted.PostedAt, "Mona Al-Saud", "Slower."),
            (edited.Summary.Value, edited.Summary.IsEdited, edited.Summary.PostedAt, edited.Summary.Author!.Name, edited.CurrentProgress));
    }

    [Fact]
    public async Task A_save_over_an_update_changed_since_it_was_read_is_refused_and_changes_nothing()
    {
        long update = await PostAsync(_mona, new Post(_project, "Week one"));
        StatusUpdateEditForm mine = await RetitleAsync(update, "Mine");
        await Updates(_lina).EditAsync(await RetitleAsync(update, "Lina's"), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateChanged, () => Updates(_mona).EditAsync(mine, Ct));
        Assert.Equal("Lina's", (await SeenAsync(update)).Title);
    }

    [Fact]
    public async Task Two_saving_one_update_at_once_keep_one_and_refuse_the_other()
    {
        for (int round = 0; round < 10; round++)
        {
            long update = await PostAsync(_mona, new Post(_project, $"Round {round}"));
            StatusUpdateEditForm left = await RetitleAsync(update, "Left");
            StatusUpdateEditForm right = await RetitleAsync(update, "Right");

            Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => Updates(_mona).EditAsync(left, Ct)), TestWorkspace.OutcomeAsync(() => Updates(_lina).EditAsync(right, Ct)));

            Assert.Equal([null, Refusal.StatusUpdateChanged], outcomes.Order());
        }
    }

    [Fact]
    public async Task Saving_an_update_unchanged_leaves_it_unedited()
    {
        long update = await PostAsync(_mona, new Post(_project, "Week one"));

        await Updates(_mona).EditAsync(
            new StatusUpdateEditForm { StatusUpdateId = update, Previous = await SeenAsync(update), Value = StatusUpdateValue.OnTrack, Title = "Week one", CurrentProgress = "**Drafts** are in.", NextSteps = "Print." }, Ct);

        Assert.False((await Updates(_mona).GetStatusUpdateAsync(update, Ct)).Summary.IsEdited);
    }

    [Fact]
    public async Task The_Project_activity_records_posting_and_deleting_and_never_edits()
    {
        long update = await PostAsync(_mona, new Post(_project, "Kick-off"));
        await Updates(_mona).EditAsync(await RetitleAsync(update, "Kick-off, revised"), Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Updates(_lina).DeleteAsync(update, Ct);

        IReadOnlyList<ProjectActivityView> activity = await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct);

        Assert.Equal(
            [(ProjectActivityKind.StatusUpdateDeleted, "Lina Farouk", "Kick-off, revised", null), (ProjectActivityKind.StatusUpdatePosted, "Mona Al-Saud", null, "Kick-off"), (ProjectActivityKind.Made, "Mona Al-Saud", null, null)],
            activity.Select(entry => (entry.Kind, entry.Actor.Name, entry.FromLabelOrName, entry.ToLabelOrName)));
    }

    [Fact]
    public async Task A_new_update_tells_only_those_it_mentions_and_an_edit_only_those_newly_mentioned()
    {
        long update = await PostAsync(_mona, new Post(_project, "Kick-off", $"Thanks [Omar](hasana:person/{_omar.Id})."));

        InboxItemView told = Assert.Single(await ToldAsync(_omar));
        Assert.Equal((NoticeKind.MentionedInStatusUpdate, _project), (told.Kind, told.ProjectId));
        Assert.Contains("Spring release", told.Text);
        Assert.Empty(await ToldAsync(_sami));
        Assert.Empty(await ToldAsync(_lina));
        Assert.Empty(await ToldAsync(_guest));

        await Updates(_mona).EditAsync(
            new StatusUpdateEditForm { StatusUpdateId = update, Previous = await SeenAsync(update), Value = StatusUpdateValue.OnTrack, Title = "Kick-off", NextSteps = $"Thanks [Omar](hasana:person/{_omar.Id}) and [Art](hasana:team/{_art})." }, Ct);

        Assert.Single(await ToldAsync(_omar));
        Assert.Equal(NoticeKind.MentionedYourTeamInStatusUpdate, Assert.Single(await ToldAsync(_sami)).Kind);
    }

    [Fact]
    public async Task Posting_editing_and_deleting_reach_who_watches_the_project()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        long update = await PostAsync(_mona, new Post(_project, "Kick-off"));
        await signal.WaitAsync();
        await Updates(_mona).EditAsync(await RetitleAsync(update, "Changed"), Ct);
        await signal.WaitAsync();
        await Updates(_mona).DeleteAsync(update, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task Two_deleting_one_update_at_once_record_it_once()
    {
        for (int round = 0; round < 10; round++)
        {
            long update = await PostAsync(_mona, new Post(_project, $"Round {round}"));

            await Task.WhenAll(DeleteUnlessGoneAsync(_mona, update), DeleteUnlessGoneAsync(_lina, update));
        }

        IReadOnlyList<ProjectActivityView> activity = await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct);
        Assert.Equal(10, activity.Count(entry => entry.Kind == ProjectActivityKind.StatusUpdateDeleted));
    }

    [Fact]
    public async Task An_edit_that_says_it_saw_a_text_longer_than_any_is_refused()
    {
        long update = await PostAsync(_mona, new Post(_project, "Week one"));
        StatusUpdateEditForm form = await RetitleAsync(update, "Week two");
        string tooLong = new('a', TaskItem.MAX_TYPED_DESCRIPTION_LENGTH + 1);
        StatusUpdateContent<StatusUpdateValue> seen = form.Previous;

        form.Previous = seen with { CurrentProgress = tooLong };
        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateTextTooLong, () => Updates(_mona).EditAsync(form, Ct));
        form.Previous = seen with { NextSteps = tooLong };
        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateTextTooLong, () => Updates(_mona).EditAsync(form, Ct));
    }

    private async Task<StatusUpdateContent<StatusUpdateValue>> SeenAsync(long updateId) => StatusUpdateContent<StatusUpdateValue>.Of(await Updates(_mona).GetStatusUpdateAsync(updateId, Ct));

    private async Task<StatusUpdateEditForm> RetitleAsync(long updateId, string title)
    {
        StatusUpdateEditForm form = Edit(updateId, title);
        form.Previous = await SeenAsync(updateId);
        return form;
    }

    private static StatusUpdateEditForm Edit(long updateId, string title) =>
        new() { StatusUpdateId = updateId, Value = StatusUpdateValue.OnTrack, Title = title };

    private Task<long> PostAsync(TestWorkspace.Member by, Post post) =>
        Updates(by).PostAsync(new NewStatusUpdateForm { ProjectId = post.ProjectId, Value = StatusUpdateValue.OnTrack, Title = post.Title, CurrentProgress = post.CurrentProgress, NextSteps = "Print." }, Ct);

    private Task<long> CreateTaskAsync(string name) => _mona.QuickAddAsync(_project, name);

    private Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct);

    private async Task DeleteUnlessGoneAsync(TestWorkspace.Member by, long updateId)
    {
        try
        {
            await Updates(by).DeleteAsync(updateId, Ct);
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.UnknownStatusUpdate)
        {
        }
    }

    private IStatusUpdateService Updates(TestWorkspace.Member member) => _workspace.Server.Api<IStatusUpdateService>(member.Browser);

    private sealed record Post(long ProjectId, string Title, string CurrentProgress = "**Drafts** are in.");
}
