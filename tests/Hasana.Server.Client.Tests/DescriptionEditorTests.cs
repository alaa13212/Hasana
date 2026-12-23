using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Drafts;
using Hasana.Server.Client.Drafts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the editor of a description holds and shows as the task is read, typed in, saved and changed elsewhere.</summary>
public sealed class DescriptionEditorTests : LocalisedContextBase
{
    private const string TYPED = "Rig the sidekick";
    private const string THEIRS = "Rig the villain";

    private static readonly TimeSpan PAUSE = TimeSpan.FromSeconds(2);
    private static readonly TaskDetail TASK = DefaultServerAnswers.SETUP_TASK_DETAIL;
    private static readonly TaskDetail CHANGED = TASK with { Description = THEIRS, StoredDescription = THEIRS };

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly DescriptionEditor _editor;

    private IReadOnlyList<SaveDraftForm> Saves => Server.Sent<IDraftService, SaveDraftForm>(service => service.SaveDraftAsync(default!, default));

    private IReadOnlyList<TaskDescriptionForm> Posts => Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default));

    public DescriptionEditorTests()
    {
        _editor = new DescriptionEditor(TASK.Id, Services.GetRequiredService<ITaskService>(), Services.GetRequiredService<IDraftService>(), _clock, () => Task.CompletedTask);
        Server.Answer<ITaskService>(service => service.DescribeTaskAsync(default!, default));
        Server.Answer<IDraftService, long>(service => service.SaveDraftAsync(default!, default), 1);
    }

    [Fact]
    public async Task A_first_read_fills_a_closed_editor_that_opens_when_asked()
    {
        await _editor.ReadAsync(TASK);

        Assert.False(_editor.IsOpen);
        Assert.Equal((TASK.Id, TASK.Description, TASK.Description), (_editor.Form.TaskId, _editor.Form.Description, _editor.Form.PreviousDescription));

        _editor.Open();

        Assert.True(_editor.IsOpen);
        Assert.True(_editor.IsSentOnLeave);
    }

    [Fact]
    public async Task A_description_only_looked_at_is_not_sent()
    {
        await _editor.ReadAsync(TASK);
        _editor.Open();

        await _editor.SaveAsync();

        Assert.Empty(Posts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_kept_draft_opens_the_editor_and_tells_whether_the_description_changed_since(bool isChanged)
    {
        Keep(Draft(TYPED, 3) with { IsDescriptionChanged = isChanged });

        await _editor.ReadAsync(TASK);

        Assert.True(_editor.IsOpen);
        Assert.False(_editor.IsSentOnLeave);
        Assert.Equal((TYPED, TASK.Description), (_editor.Form.Description, _editor.Form.PreviousDescription));
        Assert.Equal((isChanged, isChanged), (_editor.IsOvertaken, _editor.IsDraftOutdated));
    }

    [Fact]
    public async Task Typing_is_kept_as_a_draft_after_a_pause()
    {
        await TypeAsync();

        _clock.Advance(PAUSE);

        Assert.Equal((TASK.Id, DraftKind.Description, TYPED), (Saves[0].TaskId, Saves[0].Kind, Saves[0].Text));
        Assert.Equal(1, _editor.Draft.Version);
        Assert.False(_editor.IsSentOnLeave);
    }

    [Fact]
    public async Task A_draft_that_cannot_be_read_opens_the_editor_and_keeps_nothing()
    {
        Server.Fault<IDraftService, FoundDraft>(service => service.GetDraftAsync(default!, default), new HttpRequestException());

        await TypeAsync();
        _clock.Advance(PAUSE);

        Assert.True(_editor.IsOpen);
        Assert.True(_editor.Draft.CanTakeTyping);
        Assert.Empty(Saves);
    }

    [Fact]
    public async Task A_draft_from_another_tab_shows_in_an_untouched_editor_and_not_over_typing()
    {
        await _editor.ReadAsync(TASK);
        Keep(Draft("From the phone", 1));
        await _editor.FollowAsync();
        Assert.True(_editor.IsOpen);
        Assert.Equal("From the phone", _editor.Form.Description);

        _editor.Form.Description = TYPED;
        Keep(Draft("From the phone again", 2));
        await _editor.FollowAsync();

        Assert.Equal(TYPED, _editor.Form.Description);
    }

    [Fact]
    public async Task Throwing_the_draft_away_puts_the_description_back()
    {
        Keep(Draft(TYPED, 1) with { IsDescriptionChanged = true });
        await _editor.ReadAsync(TASK);

        await _editor.Draft.DiscardAsync();

        Assert.Equal(TASK.Description, _editor.Form.Description);
        Assert.False(_editor.IsOvertaken);
        Assert.Equal(0, _editor.Draft.Version);
        Assert.Single(Server.CallsTo<IDraftService>(service => service.DiscardDraftAsync(default!, default)));
    }

    [Fact]
    public async Task A_change_by_someone_else_replaces_what_nobody_typed_in()
    {
        await _editor.ReadAsync(TASK);
        _editor.Open();

        await _editor.ReadAsync(CHANGED);

        Assert.Equal((THEIRS, THEIRS), (_editor.Form.Description, _editor.Form.PreviousDescription));
        Assert.True(_editor.IsOpen);
        Assert.False(_editor.IsOvertaken);
    }

    [Fact]
    public async Task A_change_by_someone_else_stands_beside_what_is_typed_and_the_next_save_replaces_it()
    {
        await TypeAsync();

        await _editor.ReadAsync(CHANGED);

        Assert.True(_editor.IsOvertaken);
        Assert.False(_editor.IsDraftOutdated);
        Assert.False(_editor.IsSentOnLeave);
        await _editor.SaveAsync();
        Assert.Equal((TYPED, THEIRS), (Posts[0].Description, Posts[0].PreviousDescription));
    }

    [Fact]
    public async Task A_change_while_a_restored_draft_is_outdated_counts_as_one_made_while_typing()
    {
        Keep(Draft(TYPED, 1) with { IsDescriptionChanged = true });
        await _editor.ReadAsync(TASK);

        await _editor.ReadAsync(CHANGED);

        Assert.True(_editor.IsOvertaken);
        Assert.False(_editor.IsDraftOutdated);
    }

    [Fact]
    public async Task A_mention_named_anew_is_no_change()
    {
        await TypeAsync();

        await _editor.ReadAsync(TASK with { Description = "The same, named otherwise" });

        Assert.False(_editor.IsOvertaken);
        Assert.Equal(TYPED, _editor.Form.Description);
    }

    [Fact]
    public async Task A_refused_save_keeps_the_text_and_goes_on_keeping_it()
    {
        await TypeAsync();
        Server.Refuse<ITaskService>(service => service.DescribeTaskAsync(default!, default), Refusal.DescriptionChanged);

        await Assert.ThrowsAsync<RefusedException>(_editor.SaveAsync);
        _clock.Advance(PAUSE);

        Assert.Equal(TYPED, _editor.Form.Description);
        Assert.Equal(TYPED, Assert.Single(Saves).Text);
    }

    [Fact]
    public async Task A_save_closes_the_editor_on_what_the_server_kept_and_leaves_no_draft()
    {
        await TypeAsync();
        _clock.Advance(PAUSE);

        await _editor.SaveAsync();
        await _editor.FinishAsync(() => _editor.ReadAsync(CHANGED));
        _editor.Draft.Notice();
        _clock.Advance(PAUSE);

        Assert.False(_editor.IsOpen);
        Assert.Equal(THEIRS, _editor.Form.Description);
        Assert.Equal(0, _editor.Draft.Version);
        Assert.Single(Saves);
    }

    [Fact]
    public async Task A_save_whose_reload_fails_leaves_the_editor_open_and_keeps_what_is_typed_next()
    {
        await TypeAsync();
        await _editor.SaveAsync();

        await Assert.ThrowsAsync<HttpRequestException>(() => _editor.FinishAsync(() => throw new HttpRequestException()));
        _editor.Form.Description = "More";
        _editor.Draft.Notice();
        _clock.Advance(PAUSE);

        Assert.True(_editor.IsOpen);
        Assert.Equal("More", Assert.Single(Saves).Text);
    }

    [Fact]
    public async Task A_task_gone_from_sight_after_a_save_leaves_a_closed_empty_editor()
    {
        await TypeAsync();
        await _editor.SaveAsync();

        await _editor.FinishAsync(() => _editor.ReadAsync(null));

        Assert.False(_editor.IsOpen);
        Assert.Empty(_editor.Form.Description);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Losing_the_right_to_edit_or_sight_of_the_task_drops_unsaved_text_and_regaining_it_brings_the_draft_back(bool isGone)
    {
        await TypeAsync();

        await _editor.ReadAsync(isGone ? null : TASK with { CanEdit = false });
        _editor.Draft.Notice();
        _clock.Advance(PAUSE);

        Assert.False(_editor.IsOpen);
        Assert.NotEqual(TYPED, _editor.Form.Description);
        Assert.Empty(Saves);

        Keep(Draft("Kept earlier", 1));
        await _editor.FollowAsync();
        Assert.False(_editor.IsOpen);

        await _editor.ReadAsync(TASK);

        Assert.True(_editor.IsOpen);
        Assert.Equal("Kept earlier", _editor.Form.Description);
    }

    [Fact]
    public async Task A_draft_that_arrives_after_the_task_went_out_of_sight_is_not_shown()
    {
        TaskCompletionSource<FoundDraft> late = Server.HoldNext<IDraftService, FoundDraft>(service => service.GetDraftAsync(default!, default));
        Task reading = _editor.ReadAsync(TASK);

        await _editor.ReadAsync(null);
        late.SetResult(new FoundDraft(Draft(TYPED, 1)));
        await reading;

        Assert.Empty(_editor.Form.Description);
        Assert.False(_editor.IsOpen);
    }

    private static DraftView Draft(string text, long version) => new(DraftKind.Description, text, version, false, false, [], []);

    private void Keep(DraftView draft) => Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default!, default), new FoundDraft(draft));

    /// <summary>Opens the editor of the task and types in it, as its screen does.</summary>
    private async Task TypeAsync()
    {
        await _editor.ReadAsync(TASK);
        _editor.Open();
        _editor.Form.Description = TYPED;
        _editor.Draft.Notice();
    }
}
