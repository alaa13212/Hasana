using System.Net;
using System.Text;
using System.Text.Json;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.HomePages;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.HomePages;
using Hasana.Domain.Inbox;
using Hasana.Domain.PrivateNotes;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Private notes a person keeps, and the task made of one.</summary>
public sealed class PrivateNoteTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string NOTE_TEXT = "Ask **Print** about the paper";


    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly Guid _titleEditor = Guid.NewGuid();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private long _art;

    public async ValueTask InitializeAsync() => await SetUpAsync(await TestWorkspace.StartWithAgentToolsAsync(postgres));

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_person_keeps_titled_notes_with_formatted_text_pictures_and_files()
    {
        long first = await AddAsync("Paper", NOTE_TEXT);
        long second = await AddAsync("  Ink ", string.Empty);
        long picture = await UploadAsync(first, "sheet.png");
        long file = await UploadAsync(first, "prices.pdf");
        await Notes(_mona).AddToNoteAsync(new PrivateNoteAdditionForm { NoteId = first, Markdown = $"![sheet.png]({AddressOf(MentionKind.Attachment, picture)})" }, Ct);

        Assert.Equal([new PrivateNoteSummary(second, "Ink", string.Empty), new PrivateNoteSummary(first, "Paper", string.Empty)], await Notes(_mona).GetNotesAsync(Ct));
        PrivateNoteDetail note = await Notes(_mona).GetNoteAsync(first, Ct);
        Assert.Equal([picture, file], note.Files.Select(item => item.Id));
        Assert.All(note.Files, item => Assert.True(item.CanRemove));
        Assert.Contains("<strong>Print</strong>", note.Text.DescriptionHtml);
        Assert.Contains(AttachmentRoutes.ContentPathOf(picture), note.Text.DescriptionHtml);
        Assert.Equal(HttpStatusCode.OK, await Files(_mona).DownloadStatusAsync(file));
        Assert.Equal([picture, file], (await Files(_mona).Service.GetRunAsync(file, Ct)).Files.Select(item => item.Id));
    }

    [Fact]
    public async Task A_note_without_a_title_is_listed_with_its_first_words()
    {
        long note = await AddAsync(string.Empty, NOTE_TEXT + "\n\n" + new string('a', 200));

        PrivateNoteSummary listed = Assert.Single(await Notes(_mona).GetNotesAsync(Ct));
        Assert.Equal((note, string.Empty), (listed.Id, listed.Title));
        Assert.StartsWith("Ask Print about the paper", listed.Excerpt, StringComparison.Ordinal);
        Assert.InRange(listed.Excerpt.Length, 1, PrivateNoteSummary.EXCERPT_LENGTH);
    }

    [Fact]
    public async Task A_text_that_is_too_long_is_refused()
    {
        long note = await AddAsync("Paper", "Ink");
        string tooLong = new('a', TaskItem.MAX_DESCRIPTION_LENGTH);

        await TestWorkspace.AssertRefusedAsync(Refusal.PrivateNoteTextTooLong, () => Notes(_mona).DescribeNoteAsync(new PrivateNoteTextForm { NoteId = note, Description = tooLong + "a" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PrivateNoteTextTooLong, () => Notes(_mona).AddToNoteAsync(new PrivateNoteAdditionForm { NoteId = note, Markdown = tooLong }, Ct));
        Assert.Equal("Ink", (await Notes(_mona).GetNoteAsync(note, Ct)).Text.Description);
    }

    [Fact]
    public async Task A_save_taken_before_its_answer_was_lost_leaves_what_was_written_on_another_device_since()
    {
        long note = await AddAsync(string.Empty, string.Empty);
        PrivateNoteTextForm lost = new() { NoteId = note, Description = "Typed first", Turn = new SaveTurn { EditorId = Guid.NewGuid(), Number = 2 } };
        await WriteAsync("First title", lost);
        await WriteAsync("Second title", new PrivateNoteTextForm { NoteId = note, Description = "Typed on the phone since" });

        SavedDescription title = await Notes(_mona).RenameNoteAsync(new PrivateNoteTitleForm { NoteId = note, Title = "First title", Turn = new SaveTurn { EditorId = _titleEditor, Number = 2 } }, Ct);
        SavedDescription text = await Notes(_mona).DescribeNoteAsync(lost, Ct);

        Assert.Equal(("Second title", true), (title.Description, title.IsNewer));
        Assert.Equal(("Typed on the phone since", true), (text.Description, text.IsNewer));
        PrivateNoteDetail standing = await Notes(_mona).GetNoteAsync(note, Ct);
        Assert.Equal(("Second title", "Typed on the phone since"), (standing.Title, standing.Text.Description));
    }

    [Fact]
    public async Task A_text_that_never_arrived_replaces_what_was_written_on_another_device_since()
    {
        long note = await AddAsync("Paper", "Ink");
        Guid editor = Guid.NewGuid();
        await Notes(_mona).DescribeNoteAsync(new PrivateNoteTextForm { NoteId = note, Description = "Ink and", Turn = new SaveTurn { EditorId = editor, Number = 1 } }, Ct);
        await Notes(_mona).DescribeNoteAsync(new PrivateNoteTextForm { NoteId = note, Description = "Typed on the phone since" }, Ct);

        SavedDescription saved = await Notes(_mona).DescribeNoteAsync(new PrivateNoteTextForm { NoteId = note, Description = "Ink and glue", Turn = new SaveTurn { EditorId = editor, Number = 2 } }, Ct);

        Assert.Equal(("Ink and glue", false), (saved.Description, saved.IsNewer));
    }

    [Fact]
    public async Task A_save_that_arrives_late_changes_nothing()
    {
        long note = await AddAsync(string.Empty, string.Empty);
        Guid editor = Guid.NewGuid();

        await WriteAsync("Paper and ink", new PrivateNoteTextForm { NoteId = note, Description = "Second", Turn = new SaveTurn { EditorId = editor, Number = 2 } });
        await WriteAsync("Paper", new PrivateNoteTextForm { NoteId = note, Description = "First", Turn = new SaveTurn { EditorId = editor, Number = 1 } });

        PrivateNoteDetail standing = await Notes(_mona).GetNoteAsync(note, Ct);
        Assert.Equal(("Paper and ink", 1, "Second", 1), (standing.Title, standing.TitleVersion, standing.Text.Description, standing.Text.Version));
    }

    [Fact]
    public async Task Nobody_else_reads_a_note_or_its_files_not_even_a_workspace_admin()
    {
        long note = await AddAsync("Moonshot", "The moonshot plan");
        long file = await UploadAsync(note, "moonshot.md");

        foreach (TestWorkspace.Member other in new[] { _sara, _workspace.Admin })
        {
            Assert.Empty(await Notes(other).GetNotesAsync(Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Notes(other).GetNoteAsync(note, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Notes(other).RenameNoteAsync(new PrivateNoteTitleForm { NoteId = note, Title = "Mine" }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Notes(other).DescribeNoteAsync(new PrivateNoteTextForm { NoteId = note, Description = "Mine" }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Notes(other).AddToNoteAsync(new PrivateNoteAdditionForm { NoteId = note, Markdown = "Mine" }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Notes(other).DeleteNoteAsync(note, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, async () => await Notes(other).TurnIntoTaskAsync(await TaskFormAsync(note), Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Files(other).UploadAsync(new AttachmentPlace { PrivateNoteId = note }, "theirs.png"));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(other).Service.RemoveAsync(file, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(other).Service.GetRunAsync(file, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => _workspace.Server.Api<IAttachmentTextService>(other.Browser).GetTextAsync(file, Ct));
            Assert.Equal(HttpStatusCode.NotFound, await Files(other).DownloadStatusAsync(file));
            Assert.True((await _workspace.Server.Api<ISearchService>(other.Browser).SearchAsync(new SearchForm { Text = "moonshot" }, Ct)).IsEmpty);
        }

        Assert.True((await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Text = "moonshot" }, Ct)).IsEmpty);
        Assert.Equal("Moonshot", (await Notes(_mona).GetNoteAsync(note, Ct)).Title);
    }

    [Fact]
    public async Task An_agent_reads_no_note_and_no_file_of_one()
    {
        long note = await AddAsync("Paper", NOTE_TEXT);
        long file = await UploadAsync(note, "prices.pdf");
        long project = await _mona.CreateProjectAsync("Launch", _art);
        long task = await _mona.QuickAddAsync(project, "Order paper");
        await _mona.DescribeAsync(task, $"See [prices.pdf]({AddressOf(MentionKind.Attachment, file)})");
        AgentClientCalls.Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        HttpClient bearer = _workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", connected.AccessToken);

        IList<McpClientTool> tools = await agent.ListToolsAsync(cancellationToken: Ct);
        string read = JsonSerializer.Serialize(await agent.CallToolAsync("get_task", McpClientCalls.Args(new { taskId = task }), cancellationToken: Ct));

        Assert.DoesNotContain(tools, tool => (tool.Name + tool.Description).Contains("private note", StringComparison.OrdinalIgnoreCase));
        Assert.True((await agent.CallToolAsync("get_attachment_link", McpClientCalls.Args(new { attachmentId = file }), cancellationToken: Ct)).IsError);
        Assert.Contains("Order paper", read);
        Assert.DoesNotContain("prices.pdf", read);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync("/api/v1/PrivateNoteService/GetNotes", new { }, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_Mention_in_a_note_tells_nobody_and_relates_nothing_until_it_is_a_task()
    {
        long project = await _mona.CreateProjectAsync("Launch", _art);
        long mentioned = await _mona.QuickAddAsync(project, "Order paper");
        long note = await AddAsync("Paper", $"[Sara]({AddressOf(MentionKind.Person, _sara.Id)}) knows [Order paper]({AddressOf(MentionKind.Task, mentioned)})");

        Assert.Equal(0, await _workspace.ToldAsync(_sara, NoticeKind.MentionedYou));
        Assert.Empty((await _mona.Tasks.GetTaskAsync(mentioned, Ct)).RelatedTasks!.Items);

        long made = await Notes(_mona).TurnIntoTaskAsync(new PrivateNoteTaskForm { NoteId = note, Name = "Paper", ProjectId = project }, Ct);

        Assert.Equal(1, await _workspace.ToldAsync(_sara, NoticeKind.MentionedYou));
        Assert.Equal(made, Assert.Single((await _mona.Tasks.GetTaskAsync(mentioned, Ct)).RelatedTasks!.Items).Id);
    }

    [Fact]
    public async Task Turning_a_note_into_a_task_moves_its_text_and_files_gives_the_task_to_its_keeper_and_ends_the_note()
    {
        long note = await AddAsync("Paper", "Ask **Print**");
        long picture = await UploadAsync(note, "sheet.png");
        long file = await UploadAsync(note, "prices.pdf");
        await Notes(_mona).AddToNoteAsync(new PrivateNoteAdditionForm { NoteId = note, Markdown = $"![sheet.png]({AddressOf(MentionKind.Attachment, picture)})" }, Ct);
        PrivateNoteTaskForm form = await TaskFormAsync(note);

        long taskId = await Notes(_mona).TurnIntoTaskAsync(form, Ct);

        TaskDetail task = await _sara.Tasks.GetTaskAsync(taskId, Ct);
        Assert.Equal(("Order the paper", _mona.Id), (task.Name, task.Assignee!.Id));
        Assert.Contains("<strong>Print</strong>", task.DescriptionHtml);
        Assert.Contains(AttachmentRoutes.ContentPathOf(picture), task.DescriptionHtml);
        Assert.Equal([picture, file], task.Attachments!.Select(item => item.Id));
        Assert.Equal(HttpStatusCode.OK, await Files(_sara).DownloadStatusAsync(file));
        Assert.Empty(await Notes(_mona).GetNotesAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Notes(_mona).TurnIntoTaskAsync(form, Ct));
    }

    [Fact]
    public async Task A_task_that_is_refused_leaves_the_note_and_its_files_whole()
    {
        long note = await AddAsync("Paper", NOTE_TEXT);
        long file = await UploadAsync(note, "prices.pdf");
        PrivateNoteDetail before = await Notes(_mona).GetNoteAsync(note, Ct);
        long sales = await _workspace.CreateTeamAsync("Sales");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Salem", (sales, TeamRole.Member));
        long theirs = await omar.CreateProjectAsync("Prices", (sales, ItemVisibility.Private));

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingProject, () => Notes(_mona).TurnIntoTaskAsync(new PrivateNoteTaskForm { NoteId = note, Name = "Paper" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTaskName, () => Notes(_mona).TurnIntoTaskAsync(new PrivateNoteTaskForm { NoteId = note, ProjectId = theirs }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Notes(_mona).TurnIntoTaskAsync(new PrivateNoteTaskForm { NoteId = note, Name = "Paper", ProjectId = theirs }, Ct));

        Assert.Equivalent(before, await Notes(_mona).GetNoteAsync(note, Ct), strict: true);
        Assert.Equal(HttpStatusCode.OK, await Files(_mona).DownloadStatusAsync(file));
    }

    [Fact]
    public async Task A_note_turned_into_a_task_in_two_tabs_at_once_makes_one_task()
    {
        long note = await AddAsync("Paper", NOTE_TEXT);
        await UploadAsync(note, "prices.pdf");
        PrivateNoteTaskForm form = await TaskFormAsync(note);

        Refusal?[] outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => TestWorkspace.OutcomeAsync(() => Notes(_mona).TurnIntoTaskAsync(form, Ct))));

        Assert.Equal([null, Refusal.UnknownPrivateNote], outcomes.OrderBy(outcome => outcome is not null));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal(1, await db.Tasks.CountAsync(task => task.ProjectId == form.ProjectId, Ct));
    }

    [Fact]
    public async Task A_person_keeps_at_most_a_hundred_notes_two_tabs_together_too()
    {
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.PrivateNotes.AddRange(Enumerable.Range(1, PrivateNote.MAX_COUNT - 1).Select(_ => new PrivateNote { PersonId = _mona.Id }));
            await db.SaveChangesAsync(Ct);
        }

        Refusal?[] outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => TestWorkspace.OutcomeAsync(() => Notes(_mona).AddNoteAsync(Ct))));

        Assert.Equal([null, Refusal.TooManyPrivateNotes], outcomes.OrderBy(outcome => outcome is not null));
        await Notes(_sara).AddNoteAsync(Ct);
    }

    [Fact]
    public async Task A_note_takes_files_within_the_size_limit_and_no_links()
    {
        long note = await AddAsync("Paper", string.Empty);
        long limit = await Files(_mona).Service.GetSizeLimitAsync(Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.AttachmentTooLarge,
            () => Files(_mona).UploadAsync(new AttachmentPlace { PrivateNoteId = note }, ("large.mov", new ByteArrayContent(new byte[limit + 1]))));
        await TestWorkspace.AssertRefusedAsync(Refusal.PrivateNoteTitleTooLong,
            () => Notes(_mona).RenameNoteAsync(new PrivateNoteTitleForm { NoteId = note, Title = new string('a', PrivateNote.MAX_TITLE_LENGTH + 1) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment,
            () => Files(_mona).Service.AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { PrivateNoteId = note }, Url = "https://example.com" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(_mona).UploadAsync(new AttachmentPlace { PrivateNoteId = note, TaskId = 1 }, "both.png"));
        Assert.Empty((await Notes(_mona).GetNoteAsync(note, Ct)).Files);
    }

    [Fact]
    public async Task Removing_the_Widget_and_Reset_keep_the_notes()
    {
        long note = await AddAsync("Paper", NOTE_TEXT);
        IHomePageService home = _workspace.Server.Api<IHomePageService>(_mona.Browser);
        Assert.Contains(new WidgetPlace(WidgetKind.PrivateNotes), (await home.GetArrangementAsync(Ct)).Places);

        await home.RemoveWidgetAsync(new WidgetForm { Kind = WidgetKind.PrivateNotes }, Ct);
        await home.ResetAsync(Ct);

        Assert.Equal(note, Assert.Single(await Notes(_mona).GetNotesAsync(Ct)).Id);
    }

    [Fact]
    public async Task A_deactivated_persons_notes_are_kept_unseen()
    {
        long note = await AddAsync("Paper", NOTE_TEXT);
        long file = await UploadAsync(note, "prices.pdf");
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_mona.Id, Ct);

        Assert.Equal(HttpStatusCode.NotFound, await Files(_workspace.Admin).DownloadStatusAsync(file));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Notes(_workspace.Admin).GetNoteAsync(note, Ct));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal("Paper", (await db.PrivateNotes.Include(item => item.Attachments).SingleAsync(item => item.Id == note && item.Attachments.Count == 1, Ct)).Title);
    }

    [Fact]
    public async Task Live_updates_tell_only_the_keeper_of_a_note()
    {
        ChangeSignal signal = new();
        ChangeSignal other = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_mona.Browser);
        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.PrivateNotes, _mona.Id), signal.SignalAsync);
        await using IAsyncDisposable refused = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.PrivateNotes, _mona.Id), other.SignalAsync);

        long note = await Notes(_mona).AddNoteAsync(Ct);
        await signal.WaitAsync();
        await UploadAsync(note, "prices.pdf");
        await signal.WaitAsync();
        await Notes(_mona).DeleteNoteAsync(note, Ct);
        await signal.WaitAsync();

        await other.AssertNoneAsync();
    }

    [Fact]
    public async Task Deleting_a_note_or_taking_a_file_off_one_is_final_content_included()
    {
        await _workspace.DisposeAsync();
        await SetUpAsync(await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers));
        long note = await AddAsync("Paper", NOTE_TEXT);
        long taken = await UploadAsync(note, "old.pdf");
        long kept = await UploadAsync(note, "prices.pdf");

        await Files(_mona).Service.RemoveAsync(taken, Ct);

        await _workspace.RunJobsUntilFilesKeptAsync(1);
        Assert.Equal(kept, Assert.Single((await Notes(_mona).GetNoteAsync(note, Ct)).Files).Id);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(2));
        await Task.Delay(TimeSpan.FromMilliseconds(200), TimeProvider.System, Ct);
        Assert.Equal(HttpStatusCode.OK, await Files(_mona).DownloadStatusAsync(kept));

        await Notes(_mona).DeleteNoteAsync(note, Ct);

        await _workspace.RunJobsUntilFilesKeptAsync(0);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPrivateNote, () => Notes(_mona).GetNoteAsync(note, Ct));
        Assert.Empty(await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).GetDeletedAsync(Ct));
    }

    [Fact]
    public async Task Files_of_a_note_are_scanned_and_one_found_infected_stays_blocked_on_the_task()
    {
        await _workspace.DisposeAsync();
        using FakeClamAv clamAv = new();
        await SetUpAsync(await TestWorkspace.StartIsolatedAsync(postgres, builder => builder.UseSetting(FakeClamAv.SETTING, clamAv.Address)));
        long note = await AddAsync("Paper", NOTE_TEXT);
        long clean = await UploadAsync(note, ("clean.png", "clean"));
        long virus = await UploadAsync(note, ("virus.png", FakeClamAv.INFECTED));
        Assert.Equal(HttpStatusCode.NotFound, await Files(_mona).DownloadStatusAsync(clean));

        await UntilScannedAsync(note);

        Assert.Equal([ScanState.Ready, ScanState.Infected], (await Notes(_mona).GetNoteAsync(note, Ct)).Files.Select(file => file.Scan));
        Assert.Equal(HttpStatusCode.OK, await Files(_mona).DownloadStatusAsync(clean));
        Assert.Equal(HttpStatusCode.NotFound, await Files(_mona).DownloadStatusAsync(virus));
        Assert.Equal(0, await _workspace.ToldAsync(_mona, NoticeKind.FileInfected));

        long task = await Notes(_mona).TurnIntoTaskAsync(await TaskFormAsync(note), Ct);

        Assert.Equal([ScanState.Ready, ScanState.Infected], (await _mona.Tasks.GetTaskAsync(task, Ct)).Attachments!.Select(file => file.Scan));
        Assert.Equal(1, await _workspace.ToldAsync(_mona, NoticeKind.FileInfected));
    }

    private static string AddressOf(MentionKind kind, long id) => new MentionLink(kind, id).ToAddress();

    private async Task SetUpAsync(TestWorkspace workspace)
    {
        _workspace = workspace;
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
    }

    private IPrivateNoteService Notes(TestWorkspace.Member member) => _workspace.Server.Api<IPrivateNoteService>(member.Browser);

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_workspace, member);

    /// <summary>Adds a note of Mona's with a title and a text.</summary>
    private async Task<long> AddAsync(string title, string text)
    {
        long note = await Notes(_mona).AddNoteAsync(Ct);
        await WriteAsync(title, new PrivateNoteTextForm { NoteId = note, Description = text });
        return note;
    }

    /// <summary>Saves a title and a text of Mona's note, each in an editor of its own and both with the number of the text's save.</summary>
    private async Task WriteAsync(string title, PrivateNoteTextForm text)
    {
        await Notes(_mona).RenameNoteAsync(new PrivateNoteTitleForm { NoteId = text.NoteId, Title = title, Turn = new SaveTurn { EditorId = text.Turn.IsNumbered ? _titleEditor : Guid.Empty, Number = text.Turn.Number } }, Ct);
        await Notes(_mona).DescribeNoteAsync(text, Ct);
    }

    private Task<long> UploadAsync(long note, string name) => UploadAsync(note, (name, "content"));

    private Task<long> UploadAsync(long note, (string Name, string Content) file) =>
        Files(_mona).UploadAsync(new AttachmentPlace { PrivateNoteId = note }, (file.Name, new ByteArrayContent(Encoding.UTF8.GetBytes(file.Content))));

    /// <summary>What makes a task called Order the paper of a note, in a new project of Mona's.</summary>
    private async Task<PrivateNoteTaskForm> TaskFormAsync(long note) =>
        new() { NoteId = note, Name = "Order the paper", ProjectId = await _mona.CreateProjectAsync("Launch", _art) };

    /// <summary>Lets the job worker run until no file of the note waits for the scanner.</summary>
    private async Task UntilScannedAsync(long note)
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            if ((await Notes(_mona).GetNoteAsync(note, Ct)).Files.All(file => file.Scan != ScanState.Scanning))
                return;

            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail("The scan did not finish.");
    }
}
