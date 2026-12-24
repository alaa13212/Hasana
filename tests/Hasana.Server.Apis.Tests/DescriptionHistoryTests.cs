using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using static Hasana.Server.Apis.Tests.AgentClientCalls;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>The revisions a description keeps, how close saves fold into one entry and what the diff shows each reader.</summary>
public sealed class DescriptionHistoryTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan WINDOW = TimeSpan.FromMinutes(5);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.AgentTools);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_description_save_keeps_what_the_description_was_and_became_without_widening_the_entry()
    {
        await _mona.DescribeAsync(_task, "Front");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, "Front and side");

        ActivityView latest = (await HistoryAsync(_mona))[0];

        Assert.Equal((ActivityKind.DescriptionChanged, null, null), (latest.Kind, latest.From, latest.To));
        DescriptionDiff diff = await DiffOfAsync(_mona, latest);
        Assert.Equal(["Front", " and side"], diff.Lines.Single().Parts.Select(part => part.Text));
        Assert.Equal([DiffKind.Same, DiffKind.Added], diff.Lines.Single().Parts.Select(part => part.Kind));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        DescriptionRevision stored = await db.DescriptionRevisions.SingleAsync(revision => revision.Id == latest.RevisionId, Ct);
        Assert.Equal(("Front", "Front and side"), (stored.Before, stored.After));
    }

    [Fact]
    public async Task Saves_by_the_same_person_within_five_minutes_of_the_first_fold_into_one_entry_that_keeps_its_time()
    {
        await _mona.DescribeAsync(_task, "One");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await _mona.DescribeAsync(_task, "One two");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
        await _mona.DescribeAsync(_task, "One two three");

        ActivityView entry = Assert.Single(await DescriptionEntriesAsync());

        Assert.Equal(HasanaServer.START, entry.At);
        Assert.Equal([(DiffKind.Added, "One two three")], PartsOf(await DiffOfAsync(_mona, entry)));
    }

    [Fact]
    public async Task The_five_minutes_count_from_the_first_save_so_a_later_save_starts_a_new_entry()
    {
        await _mona.DescribeAsync(_task, "One");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(4));
        await _mona.DescribeAsync(_task, "Two");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await _mona.DescribeAsync(_task, "Three");

        IReadOnlyList<ActivityView> entries = await DescriptionEntriesAsync();

        Assert.Equal([HasanaServer.START.AddMinutes(6), HasanaServer.START], entries.Select(entry => entry.At));
        Assert.Equal([(DiffKind.Removed, "Two"), (DiffKind.Added, "Three")], PartsOf(await DiffOfAsync(_mona, entries[0])));
        Assert.Equal([(DiffKind.Added, "Two")], PartsOf(await DiffOfAsync(_mona, entries[1])));
    }

    [Fact]
    public async Task A_save_exactly_five_minutes_after_the_first_still_folds_and_one_a_second_later_does_not()
    {
        await _mona.DescribeAsync(_task, "One");
        _workspace.Server.Clock.Advance(WINDOW);
        await _mona.DescribeAsync(_task, "Two");
        Assert.Single(await DescriptionEntriesAsync());

        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, "Three");

        Assert.Equal(2, (await DescriptionEntriesAsync()).Count);
    }

    [Fact]
    public async Task A_save_by_another_person_between_starts_a_new_entry_for_both()
    {
        await _mona.DescribeAsync(_task, "One");
        await _huda.DescribeAsync(_task, "Two");
        await _mona.DescribeAsync(_task, "Three");

        IReadOnlyList<ActivityView> entries = await DescriptionEntriesAsync();

        Assert.Equal(["Mona Al-Saud", "Huda Nasser", "Mona Al-Saud"], entries.Select(entry => entry.Actor.Name));
        Assert.All(entries, entry => Assert.NotNull(entry.RevisionId));
    }

    [Fact]
    public async Task A_human_save_and_an_Agent_save_never_fold_in_either_order()
    {
        await using McpClient agent = await ConnectAgentAsync(_mona);
        await _mona.DescribeAsync(_task, "Human");
        await DescribeByAgentAsync(agent, "Agent");
        await DescribeByAgentAsync(agent, "Agent again");
        await _mona.DescribeAsync(_task, "Human again");

        IReadOnlyList<ActivityView> entries = await DescriptionEntriesAsync();

        Assert.Equal([false, true, false], entries.Select(entry => entry.Actor.Name.EndsWith("[bot]", StringComparison.Ordinal)));
        Assert.Equal([(DiffKind.Removed, "Agent"), (DiffKind.Added, "Human"), (DiffKind.Same, " again")], PartsOf(await DiffOfAsync(_mona, entries[0])));
        Assert.Equal([(DiffKind.Removed, "Human"), (DiffKind.Added, "Agent again")], PartsOf(await DiffOfAsync(_mona, entries[1])));
    }

    [Fact]
    public async Task A_change_undone_within_the_entrys_five_minutes_removes_the_entry_and_its_revision()
    {
        await _mona.DescribeAsync(_task, "One");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, "One two");
        long revision = (await DescriptionEntriesAsync())[0].RevisionId!.Value;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _mona.DescribeAsync(_task, "One two three");

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _mona.DescribeAsync(_task, "One");

        ActivityView only = Assert.Single(await DescriptionEntriesAsync());
        Assert.Equal(HasanaServer.START, only.At);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.DescriptionRevisions.AnyAsync(item => item.Id == revision, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDescriptionChange, () => Activity(_mona).GetDescriptionChangesAsync(_task, revision, Ct));
    }

    [Fact]
    public async Task A_change_undone_after_the_five_minutes_is_a_new_entry()
    {
        await _mona.DescribeAsync(_task, "One");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, "Two");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, "One");

        Assert.Equal(3, (await DescriptionEntriesAsync()).Count);
    }

    [Fact]
    public async Task A_change_undone_by_another_person_is_a_new_entry_and_the_first_stays()
    {
        await _mona.DescribeAsync(_task, "One");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, "Two");
        await _huda.DescribeAsync(_task, "One");

        Assert.Equal(3, (await DescriptionEntriesAsync()).Count);
    }

    [Fact]
    public async Task A_save_that_changes_nothing_adds_no_entry_and_a_fold_still_tells_new_mentions_once()
    {
        await _mona.DescribeAsync(_task, "Text");
        await _mona.DescribeAsync(_task, "Text");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _mona.DescribeAsync(_task, $"Text [@x](hasana:person/{_huda.Id})");

        Assert.Single(await DescriptionEntriesAsync());
        Assert.Single(await _workspace.Server.Api<IInboxService>(_huda.Browser).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task The_diff_shows_the_description_as_written_with_its_Markdown_marks()
    {
        await _mona.DescribeAsync(_task, "Make the **hero** [bigger](https://example.com/a)");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, "Make the _hero_ [bigger](https://example.com/b)");

        DescriptionDiff diff = await DiffOfAsync(_mona, (await DescriptionEntriesAsync())[0]);

        Assert.Equal(
            [
                (DiffKind.Same, "Make the "), (DiffKind.Removed, "**"), (DiffKind.Added, "_"), (DiffKind.Same, "hero"), (DiffKind.Removed, "**"), (DiffKind.Added, "_"),
                (DiffKind.Same, " [bigger](https://example.com/"), (DiffKind.Removed, "a"), (DiffKind.Added, "b"), (DiffKind.Same, ")"),
            ],
            PartsOf(diff));
    }

    [Fact]
    public async Task Unchanged_stretches_of_a_long_description_are_collapsed_to_a_line_of_how_many_are_hidden()
    {
        string lines = string.Join('\n', Enumerable.Range(1, 12).Select(number => $"Line {number}"));
        await _mona.DescribeAsync(_task, lines);
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, lines.Replace("Line 6", "Line six"));

        DescriptionDiff diff = await DiffOfAsync(_mona, (await DescriptionEntriesAsync())[0]);

        Assert.Equal(["Line 4", "Line 5", "Line six", "Line 7", "Line 8"], diff.Lines.Where(line => line.Folded is null).Select(line => string.Concat(line.Parts.Where(part => part.Kind != DiffKind.Removed).Select(part => part.Text))));
        Assert.Equal([3, 4], diff.Lines.Where(line => line.Folded is not null).Select(line => line.Folded!.Count));
    }

    [Fact]
    public async Task A_mention_shows_the_current_name_to_a_reader_of_it_and_a_private_item_to_one_who_may_not_read_it()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.DescribeAsync(_task, "Ask Huda");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, $"Ask [@Old name](hasana:person/{_huda.Id}) about [#9 Old title](hasana:task/{secretTask}) in [Plan](hasana:project/{secret})");
        ActivityView entry = (await DescriptionEntriesAsync())[0];

        DescriptionDiff reader = await DiffOfAsync(_mona, entry);
        DescriptionDiff outsider = await DiffOfAsync(_omar, entry);

        Assert.Equal(("Ask Huda", $" Nasser about #{secretTask} Merge teams in Reorganisation"), (TextOf(reader, DiffKind.Same), TextOf(reader, DiffKind.Added)));
        Assert.Equal(["Huda", " Nasser", $"#{secretTask} Merge teams", "Reorganisation"], reader.Lines.SelectMany(line => line.Parts).Where(part => part.IsName).Select(part => part.Text));
        Assert.Equal([MentionKind.Task, MentionKind.Project], outsider.Lines.SelectMany(line => line.Parts).Where(part => part.PrivateKind is not null).Select(part => part.PrivateKind!.Value));
        Assert.All(outsider.Lines.SelectMany(line => line.Parts).Where(part => part.PrivateKind is not null), part => Assert.Equal((DiffKind.Added, string.Empty), (part.Kind, part.Text)));
        Assert.DoesNotContain("Merge teams", Everything(outsider));
        Assert.DoesNotContain("Reorganisation", Everything(outsider));
    }

    [Fact]
    public async Task A_private_mention_shows_no_bracket_text_address_or_id_and_a_deleted_one_looks_the_same()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        long gone = await _mona.QuickAddAsync(_project, "Old plan");
        string body = $"See [Secret title](hasana:task/{secretTask}) and [Gone title](hasana:task/{gone}) and [Plan][1] [a](hasana:portfolio/4)\n\n[1]: hasana:project/{secret}\n";
        await _mona.DescribeAsync(_task, body);
        await DeletionOf(_mona).DeleteTaskAsync(gone, Ct);
        ActivityView entry = (await DescriptionEntriesAsync())[0];

        DescriptionDiff diff = await DiffOfAsync(_omar, entry);

        string text = Everything(diff);
        Assert.DoesNotContain("hasana:", text);
        Assert.DoesNotContain("Secret title", text);
        Assert.DoesNotContain("Gone title", text);
        Assert.DoesNotContain("Old plan", text);
        Assert.DoesNotContain(secretTask.ToString(), text);
        Assert.Equal([MentionKind.Task, MentionKind.Task, MentionKind.Project, MentionKind.Portfolio], diff.Lines.SelectMany(line => line.Parts).Where(part => part.PrivateKind is not null).Select(part => part.PrivateKind!.Value));
    }

    [Fact]
    public async Task An_inline_attachment_shows_its_name_to_a_reader_and_as_private_when_deleted_or_unreadable()
    {
        long picture = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png");
        long other = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, "side.png");
        await _mona.DescribeAsync(_task, $"![Old alt](hasana:attachment/{picture}) ![x](hasana:attachment/{other})");
        await new AttachmentCalls(_workspace, _mona).Service.RemoveAsync(other, Ct);
        ActivityView entry = (await DescriptionEntriesAsync())[0];

        DescriptionDiff diff = await DiffOfAsync(_huda, entry);

        Assert.Equal([(DiffKind.Added, "hero.png"), (DiffKind.Added, " "), (DiffKind.Added, string.Empty)], PartsOf(diff));
        Assert.Equal(MentionKind.Attachment, Assert.Single(diff.Lines.SelectMany(line => line.Parts), part => part.PrivateKind is not null).PrivateKind);
        Assert.DoesNotContain("Old alt", Everything(diff));
    }

    [Fact]
    public async Task A_picture_that_only_changed_its_size_shows_both_sizes()
    {
        long picture = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png");
        await _mona.DescribeAsync(_task, $"![](hasana:attachment/{picture}?size=small)");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        await _mona.DescribeAsync(_task, $"![](hasana:attachment/{picture}?size=full)");

        DescriptionDiff diff = await DiffOfAsync(_huda, (await DescriptionEntriesAsync())[0]);

        Assert.Equal([(DiffKind.Same, "hero.png"), (DiffKind.Same, "?size="), (DiffKind.Removed, "small"), (DiffKind.Added, "full")], PartsOf(diff));
    }

    [Fact]
    public async Task A_link_definition_whose_target_holds_a_private_mention_shows_nothing_of_it()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.DescribeAsync(_task, $"See [Plan] and [Other][b]\n\n[Plan]: [SECRET](hasana:task/{secretTask})\n[b]: <hasana:task/{secretTask}> \"title\"\n");

        DescriptionDiff outsider = await DiffOfAsync(_omar, (await DescriptionEntriesAsync())[0]);

        string text = Everything(outsider);
        Assert.DoesNotContain("SECRET", text);
        Assert.DoesNotContain("hasana:", text);
        Assert.DoesNotContain(secretTask.ToString(), text);
    }

    [Fact]
    public async Task Links_in_code_escaped_or_unclosed_and_of_an_unknown_kind_stay_as_written_for_everyone()
    {
        string written = "`[a](hasana:task/9)` \\[b](hasana:task/9) [c](hasana:task/9 [d](hasana:bogus/3)\n\n```\n[e](hasana:task/9)\n[f]: hasana:task/9\n```";
        await _mona.DescribeAsync(_task, written);

        DescriptionDiff outsider = await DiffOfAsync(_omar, (await DescriptionEntriesAsync())[0]);

        Assert.Equal(written, LaterText(outsider));
    }

    [Fact]
    public async Task An_autolink_of_a_task_is_text_in_the_diff_as_it_is_on_the_page()
    {
        long other = await _mona.QuickAddAsync(_project, "Merge teams");
        await _mona.DescribeAsync(_task, $"See <hasana:task/{other}>");

        DescriptionDiff reader = await DiffOfAsync(_huda, (await DescriptionEntriesAsync())[0]);

        Assert.Equal($"See <hasana:task/{other}>", TextOf(reader, DiffKind.Added));
        Assert.DoesNotContain(reader.Lines.SelectMany(line => line.Parts), part => part.PrivateKind is not null || part.IsName);
    }

    [Fact]
    public async Task A_change_only_to_items_the_reader_may_not_read_or_only_to_line_endings_has_nothing_to_see()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long first = await _mona.QuickAddAsync(secret, "Merge teams");
        long second = await _mona.QuickAddAsync(secret, "Split teams");
        await _mona.DescribeAsync(_task, $"See [a](hasana:task/{first})\r\nthen");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, $"See [b](hasana:task/{second})\nthen");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, $"See [b](hasana:task/{second})\r\nthen");
        IReadOnlyList<ActivityView> entries = await DescriptionEntriesAsync();

        DescriptionDiff swapped = await DiffOfAsync(_omar, entries[1]);
        DescriptionDiff swappedForReader = await DiffOfAsync(_mona, entries[1]);
        DescriptionDiff endings = await DiffOfAsync(_mona, entries[0]);

        Assert.False(swapped.HasChanges());
        Assert.True(swappedForReader.HasChanges());
        Assert.False(endings.HasChanges());
    }

    [Fact]
    public async Task A_save_by_another_person_that_is_undone_leaves_nothing_between_so_the_first_persons_next_save_still_folds()
    {
        await _mona.DescribeAsync(_task, "One");
        await _huda.DescribeAsync(_task, "Two");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _huda.DescribeAsync(_task, "One");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await _mona.DescribeAsync(_task, "One three");

        ActivityView entry = Assert.Single(await DescriptionEntriesAsync());
        Assert.Equal(("Mona Al-Saud", HasanaServer.START), (entry.Actor.Name, entry.At));
        Assert.Equal("One three", TextOf(await DiffOfAsync(_mona, entry), DiffKind.Added));
    }

    [Fact]
    public async Task A_private_use_character_a_person_types_is_never_read_as_a_private_item()
    {
        await _mona.DescribeAsync(_task, "Hello \uE001 there");

        DescriptionDiff diff = await DiffOfAsync(_huda, (await DescriptionEntriesAsync())[0]);

        Assert.DoesNotContain(diff.Lines.SelectMany(line => line.Parts), part => part.PrivateKind is not null);
    }

    [Fact]
    public async Task Only_a_reader_of_the_task_opens_its_changes_and_a_deleted_task_refuses_too()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.DescribeAsync(secretTask, "Hidden");
        long revision = (await HistoryAsync(_mona, secretTask)).Single(entry => entry.Kind == ActivityKind.DescriptionChanged).RevisionId!.Value;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Activity(_omar).GetDescriptionChangesAsync(secretTask, revision, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Activity(_omar).GetDescriptionChangesAsync(secretTask, TestWorkspace.UNKNOWN_ID, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDescriptionChange, () => Activity(_mona).GetDescriptionChangesAsync(secretTask, TestWorkspace.UNKNOWN_ID, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDescriptionChange, () => Activity(_mona).GetDescriptionChangesAsync(_task, revision, Ct));
        Assert.NotEmpty((await Activity(_mona).GetDescriptionChangesAsync(secretTask, revision, Ct)).Lines);

        await DeletionOf(_mona).DeleteTaskAsync(secretTask, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Activity(_mona).GetDescriptionChangesAsync(secretTask, revision, Ct));
    }

    [Fact]
    public async Task An_entry_with_no_stored_snapshot_has_no_revision_to_open()
    {
        await _mona.DescribeAsync(_task, "Text");
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.DescriptionRevisions.ExecuteDeleteAsync(Ct);

        ActivityView entry = Assert.Single(await DescriptionEntriesAsync());

        Assert.Null(entry.RevisionId);
    }

    [Fact]
    public async Task A_description_save_after_an_entry_with_no_snapshot_starts_a_new_entry_with_one()
    {
        await _mona.DescribeAsync(_task, "Text");
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.DescriptionRevisions.ExecuteDeleteAsync(Ct);

        await _mona.DescribeAsync(_task, "Text more");

        IReadOnlyList<ActivityView> entries = await DescriptionEntriesAsync();
        Assert.Equal([true, false], entries.Select(entry => entry.RevisionId is not null));
    }

    [Fact]
    public async Task The_agent_activity_list_carries_the_revision_of_a_description_an_agent_saved()
    {
        await using McpClient agent = await ConnectAgentAsync(_mona);
        await DescribeByAgentAsync(agent, "By agent");

        AgentActionView action = Assert.Single(await Activity(_mona).GetByAgentsAsync(new AgentActivityQuery(), Ct), item => item.Change?.Kind == ActivityKind.DescriptionChanged);

        Assert.Equal([(DiffKind.Added, "By agent")], PartsOf(await DiffOfAsync(_mona, action.Change!)));
    }

    [Fact]
    public async Task Earlier_revisions_of_a_description_are_not_searched_and_the_current_text_is()
    {
        await _mona.DescribeAsync(_task, "zebra crossing");
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(_task, "giraffe crossing");

        Assert.Equal(1, await SearchCountAsync("giraffe"));
        Assert.Equal(0, await SearchCountAsync("zebra"));
    }

    [Fact]
    public async Task Purging_a_task_removes_its_revisions()
    {
        await _mona.DescribeAsync(_task, "Text");
        await DeletionOf(_mona).DeleteTaskAsync(_task, Ct);
        await DeletionOf(await AdminAsync()).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _task }, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.DescriptionRevisions.AnyAsync(Ct));
    }

    [Fact]
    public async Task Two_saves_at_once_by_the_same_person_keep_one_revision_chain()
    {
        await _mona.DescribeAsync(_task, "Start");
        string previous = "Start";

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = "Left", PreviousDescription = previous }, Ct)),
            TestWorkspace.OutcomeAsync(() => _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = "Right", PreviousDescription = previous }, Ct)));

        Assert.Equal([null, Refusal.DescriptionChanged], outcomes.Order());
        ActivityView entry = Assert.Single(await DescriptionEntriesAsync());
        string current = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Description;
        Assert.Equal([(DiffKind.Added, current)], PartsOf(await DiffOfAsync(_mona, entry)));
    }

    private static string Everything(DescriptionDiff diff) => string.Concat(diff.Lines.SelectMany(line => line.Parts).Select(part => part.Text));

    private static string LaterText(DescriptionDiff diff) =>
        string.Join('\n', diff.Lines.SelectMany(line => line.Folded ?? [line]).Where(line => line.Kind != DiffKind.Removed)
            .Select(line => string.Concat(line.Parts.Where(part => part.Kind != DiffKind.Removed).Select(part => part.Text))));

    private static string TextOf(DescriptionDiff diff, DiffKind kind) =>
        string.Concat(diff.Lines.SelectMany(line => line.Folded ?? [line]).SelectMany(line => line.Parts).Where(part => part.Kind == kind).Select(part => part.Text));

    private static IReadOnlyList<(DiffKind Kind, string Text)> PartsOf(DescriptionDiff diff) =>
        diff.Lines.SelectMany(line => line.Parts).Select(part => (part.Kind, part.Text)).ToList();

    private ITaskActivityService Activity(TestWorkspace.Member member) => _workspace.Server.Api<ITaskActivityService>(member.Browser);

    private IDeletionService DeletionOf(TestWorkspace.Member member) => _workspace.Server.Api<IDeletionService>(member.Browser);

    private async Task<TestWorkspace.Member> AdminAsync() => await _workspace.AddAdminAsync("Amal Admin");

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(TestWorkspace.Member member) => HistoryAsync(member, _task);

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(TestWorkspace.Member member, long task) => Activity(member).GetActivityAsync(task, Ct);

    private async Task<IReadOnlyList<ActivityView>> DescriptionEntriesAsync() =>
        (await HistoryAsync(_mona)).Where(entry => entry.Kind == ActivityKind.DescriptionChanged).ToList();

    private Task<DescriptionDiff> DiffOfAsync(TestWorkspace.Member member, ActivityView entry) => Activity(member).GetDescriptionChangesAsync(_task, entry.RevisionId!.Value, Ct);

    private async Task<int> SearchCountAsync(string text)
    {
        SearchResults results = await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Text = text }, Ct);
        return results.Tasks.Total;
    }

    private async Task<McpClient> ConnectAgentAsync(TestWorkspace.Member owner)
    {
        Connected connected = await _workspace.Server.Agents.ConnectAsync(owner.Browser);
        return await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
    }

    private async Task DescribeByAgentAsync(McpClient agent, string description) =>
        await agent.CallToolAsync("test_describe", new Dictionary<string, object?> { ["taskId"] = _task, ["description"] = description }, cancellationToken: Ct);
}
