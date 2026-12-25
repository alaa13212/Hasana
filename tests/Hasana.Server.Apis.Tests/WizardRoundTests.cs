using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Attachments;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Answering a Wizard round on a task, finishing it, and what others see of that.</summary>
public sealed class WizardRoundTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string ROUND = """
        { "config": { "title": "Checkout" }, "questions": [
          { "id": "hero", "section": "Look", "title": "Hero", "options": ["Blue", "Red"], "followups": [{ "id": "shade", "when": ["Blue"], "title": "Shade", "options": ["Light", "Dark"] }] },
          { "id": "size", "section": "Look", "title": "Size", "type": "number", "min": 1, "max": 9 },
          { "id": "themes", "section": "Sound", "title": "Themes", "type": "batch", "options": ["Keep", "Drop"], "items": [{ "id": "intro", "label": "Intro" }, { "id": "end", "label": "End" }] }
        ] }
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _guest = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;
    private long _task;

    private IDeletionService Deletion => _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        await SeedAsync();
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_guest_answers_question_by_question_and_finds_it_again_while_others_see_only_a_count()
    {
        long round = await UploadAsync(ROUND);
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Blue", Note = "  Calm " }));
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Red" }));
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }));
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("themes", "intro") { Choice = "Keep", Note = "Short" }));
        await AnswerAsync(_mona, WizardAnswerForm.Of(round, new WizardReply("hero") { Typed = "Green" }));

        WizardFileView own = await Rounds(_guest).GetFileAsync(round, Ct);
        Assert.Equal([new WizardReply("hero") { Choice = "Red" }, new WizardReply("size") { Number = 4 }, new WizardReply("themes", "intro") { Choice = "Keep", Note = "Short" }],
            own.Replies.OrderBy(reply => reply.QuestionId, StringComparer.Ordinal));
        Assert.Equal((2, null, true), (own.Mine!.Answered, own.Mine.FinishedAt, own.Mine.IsMine));

        Assert.Empty((await Rounds(_sara).GetFileAsync(round, Ct)).Replies);
        WizardRoundSummary seen = Assert.Single(await Rounds(_sara).GetRoundsAsync(_task, Ct));
        Assert.Equal(("Checkout", 3, round), (seen.Title, seen.Total, seen.AttachmentId));
        Assert.Equal([("Huda Guest", 2), ("Mona Al-Saud", 1)], seen.People.Select(person => (person.Person.Name, person.Answered)));
        Assert.All(seen.People, person => Assert.Equal((null, null, false), (person.FinishedAt, person.FileId, person.IsMine)));
    }

    [Fact]
    public async Task An_order_and_a_half_played_bracket_are_kept_and_go_into_the_answers_file()
    {
        long round = await UploadAsync("""
            { "config": { "title": "Launch" }, "questions": [
              { "id": "fixes", "section": "Work", "title": "Fixes", "type": "rank", "options": ["Tax", "Mail", "Cart"], "detail": [{ "kind": "note", "text": "All block" }] },
              { "id": "name", "section": "Work", "title": "Name", "type": "bracket", "options": ["A", "B", "C", "D"], "extra": { "label": "More", "blocks": [{ "kind": "text", "text": "Long" }] } }
            ] }
            """);
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("fixes") { Order = ["Mail", "Cart", "Tax"] }));
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("fixes") { Order = ["Mail", "Tax", "Cart"] }));
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("name") { Winners = ["B"] }));
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("name") { Winners = ["B", "C"] }));

        WizardFileView own = await Rounds(_guest).GetFileAsync(round, Ct);
        Assert.Equal(("All block", "More", 1), (own.Round!.Questions[0].Evidence[0].Text, own.Round.Questions[1].Popups[0].Label, own.Mine!.Answered));
        Assert.Equal([new WizardReply("fixes") { Order = ["Mail", "Tax", "Cart"] }, new WizardReply("name") { Winners = ["B", "C"] }], own.Replies.OrderBy(reply => reply.QuestionId, StringComparer.Ordinal));
        foreach (WizardReply wrong in new[] { new WizardReply("fixes") { Order = ["Mail"] }, new WizardReply("name") { Winners = ["B", "C"], Choice = "B" }, new WizardReply("name") { Winners = ["Z"] } })
            Assert.Equal(Refusal.InvalidWizardAnswer, (await Assert.ThrowsAsync<RefusedException>(() => AnswerAsync(_guest, WizardAnswerForm.Of(round, wrong)))).Reason);

        long file = await Rounds(_guest).FinishAsync(round, Ct);
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("fixes")));
        IReadOnlyList<WizardReadAnswer> read = (await Rounds(_mona).GetFileAsync(file, Ct)).Answers!.Answers;
        Assert.Equal(["Mail", "Tax", "Cart"], read[0].Order);
        Assert.Equal((WizardAnswerState.Open, 2), (read[1].State, read[1].Matches.Count));

        await Files(_guest).Service.RemoveAsync(file, Ct);
        await RestoreAsync(file);
        Assert.Equal(["Mail", "Tax", "Cart"], (await Rounds(_guest).GetFileAsync(round, Ct)).Replies.Single(reply => reply.QuestionId == "fixes").Order);
    }

    [Fact]
    public async Task An_empty_answer_leaves_the_question_open_again_and_the_person_as_not_begun()
    {
        long round = await UploadAsync(ROUND);
        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Red" }));

        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("hero") { Typed = " " }));

        WizardFileView own = await Rounds(_sara).GetFileAsync(round, Ct);
        Assert.Equal((0, 0), (own.Replies.Count, own.Mine!.Answered));
        Assert.Empty(Assert.Single(await Rounds(_mona).GetRoundsAsync(_task, Ct)).People);
    }

    [Fact]
    public async Task Finishing_writes_a_file_named_after_the_round_and_person_and_leaves_the_round_as_it_was()
    {
        long round = await UploadAsync(ROUND);
        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }));

        long file = await Rounds(_sara).FinishAsync(round, Ct);

        AttachmentView added = (await AttachmentsAsync(_mona)).Single(attachment => attachment.Id == file);
        Assert.Equal(($"checkout.{_sara.Id}.json", _sara.Id, ScanState.Ready), (added.Name, added.AddedBy!.Id, added.Scan));
        JsonNode written = JsonNode.Parse(await ReadAsync(file))!;
        Assert.Equal(("decision-wizard", 3, 1, 2), ((string)written["meta"]!["tool"]!, (int)written["meta"]!["total"]!, (int)written["meta"]!["answered"]!, (int)written["meta"]!["open"]!));
        Assert.Equal(["open", "picked", "batch"], written["answers"]!.AsArray().Select(answer => (string)answer!["status"]!));
        Assert.Equal((_sara.Id, "Sara Nasser"), ((long)written["meta"]!["answered_by"]!["id"]!, (string)written["meta"]!["answered_by"]!["name"]!));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ROUND), written["round"]));
        Assert.Equal(ROUND, await ReadAsync(round));

        WizardFileView read = await Rounds(_guest).GetFileAsync(file, Ct);
        Assert.Equal((null, 1, 3, "Sara Nasser"), (read.Round, read.Answers!.Answered, read.Answers.Total, read.AnsweredBy!.Name));
        Assert.Equal(added.AddedAt, read.AnsweredAt);
        Assert.Equal(round, Assert.Single(await Rounds(_mona).GetRoundsAsync(_task, Ct)).AttachmentId);
    }

    [Fact]
    public async Task Answers_changed_after_finishing_are_seen_by_others_only_once_finished_again_and_replace_the_file()
    {
        long round = await UploadAsync(ROUND);
        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }));
        long first = await Rounds(_sara).FinishAsync(round, Ct);
        Assert.Equal(first, await Rounds(_sara).FinishAsync(round, Ct));

        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Red" }));

        WizardProgress toOthers = await ProgressAsync(_mona);
        Assert.Equal((1, first, false), (toOthers.Answered, toOthers.FileId, toOthers.IsChangedSince));
        WizardProgress toSara = await ProgressAsync(_sara);
        Assert.Equal((2, first, true), (toSara.Answered, toSara.FileId, toSara.IsChangedSince));
        Assert.Contains(await AttachmentsAsync(_mona), attachment => attachment.Id == first);

        long second = await Rounds(_sara).FinishAsync(round, Ct);

        Assert.NotEqual(first, second);
        Assert.Equal([round, second], (await AttachmentsAsync(_mona)).Select(attachment => attachment.Id).Order());
        toOthers = await ProgressAsync(_mona);
        Assert.Equal((2, second), (toOthers.Answered, toOthers.FileId));
        Assert.False((await ProgressAsync(_sara)).IsChangedSince);
    }

    [Fact]
    public async Task Only_whoever_finished_and_a_workspace_admin_take_the_file_off_which_clears_the_answers_and_restoring_brings_them_back()
    {
        long round = await UploadAsync(ROUND);
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }));
        long file = await Rounds(_guest).FinishAsync(round, Ct);
        Assert.False((await AttachmentsAsync(_mona)).Single(attachment => attachment.Id == file).CanRemove);
        Assert.True((await AttachmentsAsync(_guest)).Single(attachment => attachment.Id == file).CanRemove);
        await TestWorkspace.AssertRefusedAsync(Refusal.WizardAnswersRemovalNotAllowed, () => Files(_mona).Service.RemoveAsync(file, Ct));

        await Files(_guest).Service.RemoveAsync(file, Ct);

        Assert.Empty((await Rounds(_guest).GetFileAsync(round, Ct)).Replies);
        Assert.Empty(Assert.Single(await Rounds(_mona).GetRoundsAsync(_task, Ct)).People);

        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 7 }));
        await AnswerAsync(_guest, WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Red" }));
        long later = await Rounds(_guest).FinishAsync(round, Ct);
        await RestoreAsync(file);

        Assert.Equal([round, file], (await AttachmentsAsync(_mona)).Select(attachment => attachment.Id).Order());
        WizardFileView own = await Rounds(_guest).GetFileAsync(round, Ct);
        Assert.Equal(new WizardReply("size") { Number = 4 }, Assert.Single(own.Replies));
        Assert.Equal((1, file, false), (own.Mine!.Answered, own.Mine.FileId, own.Mine.IsChangedSince));
        Assert.NotEqual(later, own.Mine.FileId);

        await Files(_workspace.Admin).Service.RemoveAsync(file, Ct);
        Assert.Empty((await Rounds(_guest).GetFileAsync(round, Ct)).Replies);
    }

    [Theory]
    [InlineData("comment")]
    [InlineData("project")]
    public async Task A_round_anywhere_but_on_the_task_itself_is_code_and_takes_no_answers(string place)
    {
        long file = await UploadAsync(ROUND, place == "comment" ? new AttachmentPlace { TaskId = _task, IsForComment = true } : new AttachmentPlace { ProjectId = _project });

        WizardFileView view = await Rounds(_mona).GetFileAsync(file, Ct);

        Assert.Equal((null, new WizardProblem(WizardProblemKind.NotOnTask)), (view.Round, view.Problem));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWizardRound, () => AnswerAsync(_mona, WizardAnswerForm.Of(file, new WizardReply("size") { Number = 4 })));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWizardRound, () => Rounds(_mona).FinishAsync(file, Ct));
        Assert.Empty(await Rounds(_mona).GetRoundsAsync(_task, Ct));
    }

    [Fact]
    public async Task A_file_over_the_limit_a_wrong_round_and_answers_from_elsewhere_are_no_rounds()
    {
        long large = await UploadAsync(ROUND + new string(' ', WizardRound.MAX_BYTES));
        long data = await UploadAsync("[1]" + new string(' ', WizardRound.MAX_BYTES));
        long wrong = await UploadAsync("""{ "config": { "title": "T" }, "questions": [] }""");
        long foreign = await UploadAsync("""{ "meta": { "tool": "decision-wizard", "answered_by": { "id": 1, "name": "Mona" } }, "answers": [{ "issue": "Hero", "status": "open", "answer": "" }] }""");

        WizardFileView oversized = await Rounds(_sara).GetFileAsync(large, Ct);
        Assert.Equal((null, new WizardProblem(WizardProblemKind.TooLarge)), (oversized.Round, oversized.Problem));
        Assert.Null((await Rounds(_sara).GetFileAsync(data, Ct)).Problem);
        Assert.Equal(WizardProblemKind.NoQuestions, (await Rounds(_sara).GetFileAsync(wrong, Ct)).Problem!.Kind);
        WizardFileView answers = await Rounds(_sara).GetFileAsync(foreign, Ct);
        Assert.Equal((1, null, null), (answers.Answers!.Total, answers.AnsweredBy, answers.AnsweredAt));
        Assert.Empty(await Rounds(_sara).GetRoundsAsync(_task, Ct));
    }

    [Fact]
    public async Task Answers_a_question_does_not_offer_and_words_over_the_limit_are_refused()
    {
        long round = await UploadAsync(ROUND);

        foreach (WizardReply wrong in new[] { new WizardReply("hero") { Choice = "Pink" }, new WizardReply("size") { Number = 10 }, new WizardReply("gone") { Choice = "Red" }, new WizardReply("hero") { Typed = "A\0" } })
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidWizardAnswer, () => AnswerAsync(_sara, WizardAnswerForm.Of(round, wrong)));

        await TestWorkspace.AssertRefusedAsync(Refusal.WizardAnswerTooLong, () => AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("hero") { Typed = new string('a', WizardAnswerForm.MAX_TEXT_LENGTH + 1) })));
        Assert.Null((await Rounds(_sara).GetFileAsync(round, Ct)).Mine);
    }

    [Fact]
    public async Task A_round_out_of_reach_taken_off_or_still_being_scanned_is_unknown()
    {
        long round = await UploadAsync(ROUND);
        await AssertUnknownAsync(_omar, round);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Rounds(_omar).GetRoundsAsync(_task, Ct));

        await SetScanAsync(round, ScanState.Scanning);
        await AssertUnknownAsync(_sara, round);
        Assert.Empty(await Rounds(_sara).GetRoundsAsync(_task, Ct));

        await SetScanAsync(round, ScanState.Ready);
        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }));
        await Files(_mona).Service.RemoveAsync(round, Ct);
        await AssertUnknownAsync(_sara, round);

        await RestoreAsync(round);
        Assert.Equal(1, (await ProgressAsync(_mona)).Answered);
    }

    [Fact]
    public async Task Purging_the_round_leaves_the_finished_answers()
    {
        long round = await UploadAsync(ROUND);
        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }));
        long file = await Rounds(_sara).FinishAsync(round, Ct);
        await Files(_mona).Service.RemoveAsync(round, Ct);
        await Deletion.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = round }, Ct);

        Assert.Equal("Sara Nasser", (await Rounds(_mona).GetFileAsync(file, Ct)).AnsweredBy!.Name);
        await Files(_sara).Service.RemoveAsync(file, Ct);
        await RestoreAsync(file);
        Assert.Equal(file, Assert.Single(await AttachmentsAsync(_mona)).Id);
    }

    [Fact]
    public async Task A_storage_that_never_answers_only_hides_the_round_from_its_task()
    {
        await _workspace.DisposeAsync();
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        await SeedAsync();
        await UploadAsync(ROUND);
        _workspace.Server.Files.IsSilent = true;
        Task<IReadOnlyList<WizardRoundSummary>> reading = Rounds(_sara).GetRoundsAsync(_task, Ct);
        while (!reading.IsCompleted)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Ct);
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Empty(await reading);
    }

    [Fact]
    public async Task A_task_with_many_JSON_files_reads_a_few_at_a_time_and_a_failed_one_not_again_at_once()
    {
        await _workspace.DisposeAsync();
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        await SeedAsync();
        const int files = 9;
        const int atATime = 4;
        for (int count = 0; count < files; count++)
            await UploadAsync(ROUND);

        InMemoryAttachmentStorage storage = _workspace.Server.Files;
        int before = storage.Opens;
        storage.IsSilent = true;
        Task<IReadOnlyList<WizardRoundSummary>>[] readings = [Rounds(_sara).GetRoundsAsync(_task, Ct), Rounds(_mona).GetRoundsAsync(_task, Ct)];
        while (storage.Opens == before)
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Ct);

        await Task.Delay(TimeSpan.FromMilliseconds(300), TimeProvider.System, Ct);
        Assert.Equal(atATime, storage.Opens - before);

        storage.IsSilent = false;
        storage.IsFailing = true;
        while (!readings.All(reading => reading.IsCompleted) || storage.Opens - before < files)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Ct);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Ct);
        Assert.Empty(await Rounds(_sara).GetRoundsAsync(_task, Ct));
        Assert.Equal(files, storage.Opens - before);

        storage.IsFailing = false;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(files, (await Rounds(_sara).GetRoundsAsync(_task, Ct)).Count);
    }

    [Fact]
    public async Task A_storage_that_fails_hides_the_round_from_its_task_and_loses_no_answers_on_finishing()
    {
        await _workspace.DisposeAsync();
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        await SeedAsync();
        long round = await UploadAsync(ROUND);
        _workspace.Server.Files.IsFailing = true;
        Assert.Empty(await Rounds(_sara).GetRoundsAsync(_task, Ct));
        _workspace.Server.Files.IsFailing = false;
        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }));

        _workspace.Server.Files.IsFailingSaves = true;
        await Assert.ThrowsAnyAsync<Exception>(() => Rounds(_sara).FinishAsync(round, Ct));
        _workspace.Server.Files.IsFailingSaves = false;

        Assert.Equal((1, null), ((await ProgressAsync(_sara)).Answered, (await ProgressAsync(_sara)).FileId));
        await Rounds(_sara).FinishAsync(round, Ct);
        Assert.NotNull((await ProgressAsync(_mona)).FileId);
    }

    [Fact]
    public async Task Answers_and_finishes_sent_at_once_all_count_and_leave_one_file()
    {
        long round = await UploadAsync(ROUND);
        await Task.WhenAll(AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 })), AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Red" })),
            AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("themes", "intro") { Choice = "Keep" })), AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("themes", "end") { Choice = "Drop" })));
        Assert.Equal(3, (await ProgressAsync(_sara)).Answered);

        await Task.WhenAll(Rounds(_sara).FinishAsync(round, Ct), Rounds(_sara).FinishAsync(round, Ct), Rounds(_sara).FinishAsync(round, Ct));

        Assert.Equal(2, (await AttachmentsAsync(_mona)).Count);
        Assert.False((await ProgressAsync(_sara)).IsChangedSince);
    }

    [Fact]
    public async Task The_next_copy_of_a_repeating_task_carries_the_round_and_nobodys_answers()
    {
        long round = await UploadAsync(ROUND);
        await AnswerAsync(_sara, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }));
        await Rounds(_sara).FinishAsync(round, Ct);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime).AddDays(3)), Ct);
        await _mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _task, Kind = RepeatKind.Weekly, Weekdays = [DayOfWeek.Sunday] }, Ct);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        long copy = await db.Tasks.Where(task => task.ProjectId == _project && task.Id != _task).Select(task => task.Id).SingleAsync(Ct);
        Assert.Equal("checkout.json", Assert.Single((await _mona.Tasks.GetTaskAsync(copy, Ct)).Attachments!).Name);
        Assert.Empty(Assert.Single(await Rounds(_sara).GetRoundsAsync(copy, Ct)).People);
    }

    private async Task SeedAsync()
    {
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
        _guest = await _workspace.AddPersonToAsync("Huda Guest", (art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", (art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = _guest.Id }, Ct);
    }

    private IWizardRoundService Rounds(TestWorkspace.Member member) => _workspace.Server.Api<IWizardRoundService>(member.Browser);

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_workspace, member);

    private Task<long> UploadAsync(string text, AttachmentPlace? place = null) =>
        Files(_mona).UploadAsync(place ?? new AttachmentPlace { TaskId = _task }, ("checkout.json", new ByteArrayContent(Encoding.UTF8.GetBytes(text))));

    private Task AnswerAsync(TestWorkspace.Member member, WizardAnswerForm form) => Rounds(member).AnswerAsync(form, Ct);

    private Task RestoreAsync(long attachment) => Deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = attachment }, Ct);

    private async Task<IReadOnlyList<AttachmentView>> AttachmentsAsync(TestWorkspace.Member member) => (await member.Tasks.GetTaskAsync(_task, Ct)).Attachments!;

    /// <summary>How far the one person who began the one round of the task is, as <paramref name="member" /> sees it.</summary>
    private async Task<WizardProgress> ProgressAsync(TestWorkspace.Member member) => Assert.Single(Assert.Single(await Rounds(member).GetRoundsAsync(_task, Ct)).People);

    private async Task<string> ReadAsync(long attachment)
    {
        using HttpResponseMessage response = await Files(_guest).DownloadAsync(attachment);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private async Task SetScanAsync(long attachment, ScanState scan)
    {
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<HasanaDbContext>().Attachments.Where(item => item.Id == attachment).ExecuteUpdateAsync(set => set.SetProperty(item => item.Scan, scan), Ct);
    }

    private async Task AssertUnknownAsync(TestWorkspace.Member member, long round)
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Rounds(member).GetFileAsync(round, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => AnswerAsync(member, WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 })));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Rounds(member).FinishAsync(round, Ct));
    }
}
