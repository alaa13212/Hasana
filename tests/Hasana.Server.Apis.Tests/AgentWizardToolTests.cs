using System.Text;
using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Agents;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent asks, reads and answers Wizard rounds with, driven through the MCP endpoint.</summary>
public sealed class AgentWizardToolTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Runs before a stored file is attached.</summary>
    private readonly BeforeQuery _attaching = new("INSERT INTO attachments");

    /// <summary>Runs before someone new to the task is made its Follower.</summary>
    private readonly BeforeQuery _following = new("INSERT INTO task_followers");

    private TestWorkspace _workspace = null!;

    /// <summary>Leads the team, owns the task and has the agent.</summary>
    private TestWorkspace.Member _mona = null!;

    private TestWorkspace.Member _sara = null!;

    /// <summary>Is in no team, so reads the private project's task only as a Follower.</summary>
    private TestWorkspace.Member _omar = null!;

    private long _task;
    private McpClient _agent = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _workspace.Server.Intercept(_attaching, _following);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _task = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Spring release", (art, ItemVisibility.Private)), "Sketch the hero");
        _agent = await OpenAsync(_mona);
    }

    public async ValueTask DisposeAsync()
    {
        await _agent.DisposeAsync();
        await _workspace.DisposeAsync();
    }

    [Fact]
    public async Task An_agent_asks_its_own_person_and_others_and_each_is_told_and_waited_for()
    {
        long round = await AddAsync(_mona, _omar);

        WizardRoundSummary added = Assert.Single(await Rounds(_mona).GetRoundsAsync(_task, Ct));
        Assert.Equal((round, "Checkout"), (added.AttachmentId, added.Title));
        Assert.Equal([(_mona.Id, true), (_omar.Id, true)], added.People.Select(person => (person.Person.Id, person.IsAsked)));
        Assert.Equal("checkout-round2.json", Assert.Single((await _mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!).Name);
        foreach (TestWorkspace.Member asked in new[] { _mona, _omar })
        {
            InboxItemView item = Assert.Single(await ItemsAsync(asked, InboxQueue.ReviewsForMe));
            Assert.Equal((NoticeKind.WizardRoundAsked, "Mona Al-Saud[bot]", false), (item.Kind, item.Actor.Name, item.Standing.IsSettled));
        }
    }

    [Fact]
    public async Task A_wrong_file_is_answered_with_every_mistake_and_nothing_is_added()
    {
        const string wrong = """
            { "config": { "needs_wizard": "new" }, "questions": [
              { "id": "a", "section": "S", "title": "A", "options": ["One", "One"] },
              { "id": "b", "section": "S", "title": "B", "options": ["One", "Two"] },
              { "id": "b", "section": "S", "title": "C", "options": ["One", "Two"] },
              { "id": "d", "section": "S", "title": "D", "type": "rank", "options": ["One"] }
            ] }
            """;

        Assert.Equal(
            """
            Refused: WrongWizardRound. Nothing was added. Each mistake:
            MissingTitle. These questions have no title, so they show as code.
            WrongVersion. The wizard version this file asks for cannot be read, so it shows as code.
            question 1: RepeatedOption. two options have the same label, so the file shows as code.
            question 3: RepeatedId. an id is used twice, so the file shows as code.
            question 4: WrongRanking. a ranking needs 2 to 10 options, so the file shows as code.
            """.ReplaceLineEndings("\n"), await TryAddAsync(wrong));
        Assert.EndsWith("\nNotJson. This file is not readable JSON, so it cannot show as questions.", await TryAddAsync(WizardFiles.ROUND + ","), StringComparison.Ordinal);
        Assert.EndsWith("\nNotRound. This file holds no questions to answer.", await TryAddAsync("""{ "name": "package" }"""), StringComparison.Ordinal);
        Assert.EndsWith("\nBackup. This is a backup of several rounds, so it shows as code.", await TryAddAsync("""{ "meta": { "kind": "backup" }, "rounds": [] }"""), StringComparison.Ordinal);
        Assert.EndsWith("\nNoQuestions. This file has no questions, so it shows as code.", await TryAddAsync("""{ "config": { "title": "T" }, "questions": [] }"""), StringComparison.Ordinal);
        Assert.EndsWith("\nTooLarge. This file is too large to show as questions.", await TryAddAsync(WizardFiles.ROUND + new string(' ', WizardRound.MAX_BYTES)), StringComparison.Ordinal);

        Assert.Empty((await _mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!);
    }

    [Fact]
    public async Task A_person_nobody_knows_or_a_task_the_person_may_not_change_leaves_nothing_behind()
    {
        await _agent.AssertRefusedAsync(Refusal.UnknownPerson, ("add_wizard_round", McpClientCalls.Args(NewRound(WizardFiles.ROUND, 987_654))));
        await using McpClient outsider = await OpenAsync(_omar);
        await outsider.AssertRefusedAsync(Refusal.UnknownTask, ("add_wizard_round", McpClientCalls.Args(NewRound(WizardFiles.ROUND, _omar.Id))));

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await _agent.AssertRefusedAsync(Refusal.WizardRoundClosed, ("add_wizard_round", McpClientCalls.Args(NewRound(WizardFiles.ROUND, _mona.Id))));

        Assert.Empty((await _mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!);
        Assert.Empty(_workspace.Server.Files.Keys);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.Jobs.AnyAsync(job => job.Type.Contains("ReleaseAttachmentContent"), Ct));
    }

    [Fact]
    public async Task A_person_deactivated_while_the_round_is_added_leaves_no_content_in_the_storage()
    {
        _attaching.Run(async () =>
        {
            Assert.Single(_workspace.Server.Files.Keys);
            await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);
        });

        await _agent.AssertRefusedAsync(Refusal.PersonDeactivated, ("add_wizard_round", McpClientCalls.Args(NewRound(WizardFiles.ROUND, _omar.Id))));

        Assert.Empty(_workspace.Server.Files.Keys);
        Assert.Empty((await _mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!);
    }

    [Fact]
    public async Task A_round_whose_adding_loses_a_race_is_added_again_with_one_copy_of_its_content()
    {
        int follows = 0;
        _following.Run(async () =>
        {
            follows++;
            await _workspace.FollowDirectlyAsync(_task, _omar);
        });

        await AddAsync(_omar);

        Assert.Equal(1, follows);
        Assert.Single(_workspace.Server.Files.Keys);
        Assert.Single((await _mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!);
        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.WizardRoundAsked));
    }

    [Fact]
    public async Task An_agent_that_asked_its_own_person_tells_them_again_once_they_finish_and_a_person_who_named_themselves_is_not_told()
    {
        long round = await AddAsync(_mona, _omar);
        await Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }), Ct);
        await Rounds(_mona).FinishAsync(round, Ct);
        InboxItemView told = Assert.Single(await ItemsAsync(_mona, InboxQueue.WaitingOnOthers));
        Assert.Equal((NoticeKind.WizardRoundFinished, _mona.Id, "Mona Al-Saud"), (told.Kind, told.Actor.Id, told.Actor.Name));

        await Rounds(_omar).FinishAsync(round, Ct);
        Assert.Equal(2, await _workspace.ToldAsync(_mona, NoticeKind.WizardRoundFinished));

        long byHand = await new AttachmentCalls(_workspace, _sara).UploadAsync(new AttachmentPlace { TaskId = _task }, ("own.json", new ByteArrayContent(Encoding.UTF8.GetBytes(WizardFiles.ROUND))));
        await Rounds(_sara).ChangeAskedAsync(new WizardAskForm { AttachmentId = byHand, PersonIds = [_sara.Id] }, Ct);
        await Rounds(_sara).FinishAsync(byHand, Ct);
        Assert.Equal((0, 0), (await _workspace.ToldAsync(_sara, NoticeKind.WizardRoundAsked), await _workspace.ToldAsync(_sara, NoticeKind.WizardRoundFinished)));
    }

    [Fact]
    public async Task An_agent_answers_only_what_its_person_left_open_and_changes_its_own_until_the_set_is_finished()
    {
        long round = await AddAsync(_mona);
        await Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Blue" }), Ct);
        await Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("themes", "intro") { Note = "Ask Sara" }), Ct);

        Assert.Equal("Refused: WizardAnswerNotOpen. Question hero. No answer of the call was saved.", await TryAnswerAsync(round, new { questionId = "size", number = 3 }, new { questionId = "hero", choice = "Red" }));
        Assert.Equal("Refused: WizardAnswerNotOpen. Question themes, row intro. No answer of the call was saved.", await TryAnswerAsync(round, new { questionId = "themes", lineId = "intro", choice = "Keep" }));
        Assert.Equal("Refused: InvalidWizardAnswer. Question size. No answer of the call was saved.", await TryAnswerAsync(round, new { questionId = "size", number = 30 }));
        Assert.Equal(["hero", "themes"], await MineAsync(round, reply => reply.QuestionId));

        await AnswerAsync(round, new { questionId = "shade", choice = "Dark" }, new { questionId = "size", number = 3 });
        await AnswerAsync(round, new { questionId = "size", number = 5, note = "Fits" }, new { questionId = "themes", lineId = "end", choice = "Drop" });
        await AnswerAsync(round, new { questionId = "themes", lineId = "end" });
        Assert.Equal(["hero False", "shade True", "size True", "themes False"], await MineAsync(round, reply => $"{reply.QuestionId} {reply.IsByAgent}"));

        await _agent.CallOkAsync("answer_wizard_round", new { answers = new { attachmentId = round, shouldFinish = true } });

        Assert.StartsWith("Refused: WizardAnswerNotOpen. Question size.", await TryAnswerAsync(round, new { questionId = "size", number = 6 }), StringComparison.Ordinal);
        Assert.Equal(5, (await Rounds(_mona).GetFileAsync(round, Ct)).Replies.Single(reply => reply.QuestionId == "size").Number);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_agent_may_not_close_a_follow_up_its_person_answered_or_noted(bool isAnswered)
    {
        const string refused = "Refused: WizardFollowUpAnswered. Question hero. No answer of the call was saved.";
        long round = await AddAsync(_mona);
        await AnswerAsync(round, new { questionId = "hero", choice = "Blue" });
        await Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, isAnswered ? new WizardReply("shade") { Choice = "Dark" } : new WizardReply("shade") { Note = "Ask Sara" }), Ct);

        Assert.Equal(refused, await TryAnswerAsync(round, new { questionId = "size", number = 3 }, new { questionId = "hero", choice = "Red" }));
        Assert.Equal(refused, await TryAnswerAsync(round, new { questionId = "hero" }));
        CallToolResult finishing = await _agent.CallToolAsync("answer_wizard_round",
            McpClientCalls.Args(new { answers = new { attachmentId = round, answers = new object[] { new { questionId = "hero", choice = "Red" } }, shouldFinish = true } }), cancellationToken: Ct);

        Assert.True(finishing.IsError);
        Assert.Equal(["hero True", "shade False"], await MineAsync(round, reply => $"{reply.QuestionId} {reply.IsByAgent}"));
        Assert.Null((await Rounds(_mona).GetFileAsync(round, Ct)).Mine!.FinishedAt);
        await AnswerAsync(round, new { questionId = "hero", choice = "Blue", note = "Calm" });
    }

    [Fact]
    public async Task An_agent_may_close_a_follow_up_it_answered_itself()
    {
        long round = await AddAsync(_mona);
        await AnswerAsync(round, new { questionId = "hero", choice = "Blue" }, new { questionId = "shade", choice = "Dark" });

        await AnswerAsync(round, new { questionId = "hero", choice = "Red" });

        Assert.Equal("Red", (await Rounds(_mona).GetFileAsync(round, Ct)).Replies.Single(reply => reply.QuestionId == "hero").Choice);
    }

    [Fact]
    public async Task Someone_who_took_back_all_they_said_has_not_begun_and_someone_who_finished_with_nothing_has()
    {
        long round = await AddAsync(_mona, _sara);
        await Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = 7 }), Ct);
        await Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size")), Ct);
        await Rounds(_sara).FinishAsync(round, Ct);

        IReadOnlyList<WizardProgress> people = Assert.Single(await Rounds(_mona).GetRoundsAsync(_task, Ct)).People;

        Assert.Equal([(_mona.Id, false), (_sara.Id, true)], people.Select(person => (person.Person.Id, person.HasBegun)));
        Assert.False((await Rounds(_mona).GetFileAsync(round, Ct)).Mine!.HasBegun);
    }

    [Fact]
    public async Task An_agent_finishes_for_a_person_who_never_opened_the_round_and_the_file_marks_what_it_gave()
    {
        long round = await AddAsync(_mona);
        await using McpClient omars = await OpenAsync(_omar);
        await Rounds(_mona).ChangeAskedAsync(new WizardAskForm { AttachmentId = round, PersonIds = [_omar.Id] }, Ct);

        await omars.CallOkAsync("answer_wizard_round", new { answers = new { attachmentId = round, answers = new object[] { new { questionId = "size", number = 4 }, new { questionId = "themes", lineId = "end", choice = "Keep" } }, shouldFinish = true } });

        Assert.True(Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe)).Standing.IsSettled);
        Assert.Equal("Omar Salem[bot]", Assert.Single(await ItemsAsync(_mona, InboxQueue.WaitingOnOthers)).Actor.Name);
        WizardProgress omar = Assert.Single(await Rounds(_sara).GetRoundsAsync(_task, Ct)).People.Single(person => person.Person.Id == _omar.Id);
        Assert.Equal((1, true, true), (omar.Answered, omar.FinishedAt is not null, omar.IsFinishedByAgent));
        WizardFileView file = await Rounds(_sara).GetFileAsync(omar.FileId!.Value, Ct);
        Assert.Equal("Omar Salem[bot]", file.AnsweredBy!.Name);
        Assert.Equal([("Hero", false), ("Size", true), ("Themes", false)], file.Answers!.Answers.Select(answer => (answer.Title, answer.IsByAgent)));
        Assert.Equal([("Intro", false), ("End", true)], file.Answers.Answers[2].Lines.Select(line => (line.Label, line.IsByAgent)));
    }

    [Fact]
    public async Task The_mark_goes_when_the_person_changes_the_answer_and_stays_when_they_only_finish_or_say_the_same()
    {
        long round = await AddAsync(_mona);
        await AnswerAsync(round, new { questionId = "hero", choice = "Red" }, new { questionId = "size", number = 3 });

        await Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Red" }), Ct);
        await Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = 7 }), Ct);
        long file = await Rounds(_mona).FinishAsync(round, Ct);

        Assert.Equal(["hero True", "size False"], await MineAsync(round, reply => $"{reply.QuestionId} {reply.IsByAgent}"));
        WizardFileView read = await Rounds(_sara).GetFileAsync(file, Ct);
        Assert.Equal(("Mona Al-Saud", true, false), (read.AnsweredBy!.Name, read.Answers!.Answers[0].IsByAgent, read.Answers.Answers[1].IsByAgent));

        await _workspace.Server.Api<IAttachmentService>(_mona.Browser).RemoveAsync(file, Ct);
        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = file }, Ct);
        Assert.Equal(["hero True", "size False"], await MineAsync(round, reply => $"{reply.QuestionId} {reply.IsByAgent}"));
    }

    [Fact]
    public async Task An_agent_and_its_person_who_answer_a_question_at_once_leave_the_persons_answer()
    {
        long round = await AddAsync(_mona);

        await Task.WhenAll(
            _agent.CallToolAsync("answer_wizard_round", Answers(round, new { questionId = "size", number = 3 }), cancellationToken: Ct).AsTask(),
            Rounds(_mona).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = 7 }), Ct));

        Assert.Equal(["7 False"], await MineAsync(round, reply => $"{reply.Number} {reply.IsByAgent}"));
    }

    [Fact]
    public async Task A_round_is_read_with_everyones_state_and_finished_answers_while_unfinished_ones_of_others_stay_hidden()
    {
        long round = await AddAsync(_mona, _sara, _omar);
        await Rounds(_sara).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Blue" }), Ct);
        await Rounds(_sara).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("shade") { Choice = "Dark" }), Ct);
        await Rounds(_sara).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Red", Note = "Bold" }), Ct);
        await Rounds(_sara).FinishAsync(round, Ct);
        await Rounds(_sara).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = 9 }), Ct);
        await Rounds(_omar).AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = 2 }), Ct);
        await using McpClient reader = await OpenAsync(_mona, AgentAccess.ReadOnly);

        AgentWizardRound read = await reader.ReadAsync<AgentWizardRound>("get_wizard_round", new { attachmentId = round });

        Assert.Equal((round, _task, "Checkout", false), (read.AttachmentId, read.TaskId, read.Title, read.IsClosed));
        Assert.Equal(["hero", "size", "themes"], read.Questions.Select(question => question.Id));
        Assert.Equal("shade", Assert.Single(read.Questions[0].FollowUps).Id);
        Assert.Empty(read.Mine);
        Assert.Equal([(_mona.Id, AgentWizardPersonState.NotStarted, 0), (_omar.Id, AgentWizardPersonState.Answering, 1), (_sara.Id, AgentWizardPersonState.Finished, 1)],
            read.People.Select(person => (person.Id, person.State, person.Answered)));
        Assert.Equal([null, null], read.People.Take(2).Select(person => person.Answers));
        Assert.Equal([new WizardReply("hero") { Choice = "Red", Note = "Bold" }], read.People[2].Answers!);
        await reader.AssertRefusedAsync(Refusal.NotWizardRound, ("get_wizard_round", McpClientCalls.Args(new { attachmentId = read.People[2].AnswersFileId })));
        await using McpClient stranger = await OpenAsync(await _workspace.AddPersonAsync("Badr Faisal"));
        await stranger.AssertRefusedAsync(Refusal.UnknownAttachment, ("get_wizard_round", McpClientCalls.Args(new { attachmentId = round })));
    }

    [Fact]
    public async Task A_picture_the_file_holds_is_left_out_of_what_an_agent_reads()
    {
        const string picture = "data:image/gif;base64,R0lGODlhAQABAAAAACH5BAEKAAEALAAAAAABAAEAAAICTAEAOw==";
        CreatedItem added = await _agent.ReadAsync<CreatedItem>("add_wizard_round",
            NewRound($$"""{ "config": { "title": "T" }, "questions": [{ "id": "a", "section": "S", "title": "A", "options": ["One"], "detail": [{ "kind": "image", "src": "{{picture}}", "text": "The hero" }] }] }"""));

        AgentWizardRound read = await _agent.ReadAsync<AgentWizardRound>("get_wizard_round", new { attachmentId = added.Id });

        WizardEvidence shown = Assert.Single(read.Questions[0].Evidence);
        Assert.Equal((WizardEvidenceKind.Picture, "The hero", null), (shown.Kind, shown.Text, shown.Picture));
        Assert.Equal(picture, (await Rounds(_mona).GetFileAsync(added.Id, Ct)).Round!.Questions[0].Evidence[0].Picture);
    }

    [Fact]
    public async Task A_call_that_neither_answers_nor_finishes_is_refused()
    {
        long round = await AddAsync(_mona);

        await _agent.AssertRefusedAsync(Refusal.NoWizardAnswers, ("answer_wizard_round", Answers(round)));
        await _agent.AssertRefusedAsync(Refusal.NoWizardAnswers, ("answer_wizard_round", McpClientCalls.Args(new { answers = new { attachmentId = 999999 } })));
        await _agent.CallOkAsync("answer_wizard_round", new { answers = new { attachmentId = round, shouldFinish = true } });
    }

    [Fact]
    public async Task A_closed_round_takes_no_answers_from_an_agent_and_a_closed_task_no_round()
    {
        long round = await AddAsync(_mona);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.Equal("Refused: WizardRoundClosed.", await TryAnswerAsync(round, new { questionId = "size", number = 3 }));
        await _agent.AssertRefusedAsync(Refusal.WizardRoundClosed, ("answer_wizard_round", McpClientCalls.Args(new { answers = new { attachmentId = round, shouldFinish = true } })));
        await _agent.AssertRefusedAsync(Refusal.WizardRoundClosed, ("add_wizard_round", McpClientCalls.Args(NewRound(WizardFiles.ROUND, _mona.Id))));

        Assert.True((await _agent.ReadAsync<AgentWizardRound>("get_wizard_round", new { attachmentId = round })).IsClosed);
        Assert.Single((await _mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!);
    }

    [Fact]
    public async Task A_connection_that_may_only_read_is_refused_attaching_and_answering_and_no_tool_closes_a_round_or_decides()
    {
        long round = await AddAsync(_mona);
        await using McpClient reader = await OpenAsync(_mona, AgentAccess.ReadOnly);

        await reader.AssertRefusedAsync(Refusal.AgentIsReadOnly, ("add_wizard_round", McpClientCalls.Args(NewRound(WizardFiles.ROUND, _mona.Id))));
        await reader.AssertRefusedAsync(Refusal.AgentIsReadOnly, ("answer_wizard_round", Answers(round, new { questionId = "size", number = 3 })));

        IList<McpClientTool> tools = await _agent.ListToolsAsync(cancellationToken: Ct);
        Assert.Equal(["add_wizard_round", "answer_wizard_round", "get_wizard_round"], tools.Select(tool => tool.Name).Where(name => name.Contains("wizard", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(tools, tool => tool.Name.Contains("verdict", StringComparison.Ordinal) || tool.Name.Contains("decide", StringComparison.Ordinal) || tool.Name.Contains("remove_attachment", StringComparison.Ordinal));
        Assert.Equal(["get_attachment_link", "get_wizard_round"], tools.Where(tool => tool.ProtocolTool.Annotations?.ReadOnlyHint == true).Select(tool => tool.Name)
            .Where(name => name is "get_attachment_link" || name.Contains("wizard", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    private object NewRound(string content, params long[] personIds) => new { round = new { taskId = _task, name = "checkout-round2", content, personIds } };

    private async Task<long> AddAsync(params TestWorkspace.Member[] asked) =>
        (await _agent.ReadAsync<CreatedItem>("add_wizard_round", NewRound(WizardFiles.ROUND, [.. asked.Select(member => member.Id)]))).Id;

    private async Task<string> TryAddAsync(string content)
    {
        CallToolResult refused = await _agent.CallToolAsync("add_wizard_round", McpClientCalls.Args(NewRound(content, _mona.Id)), cancellationToken: Ct);
        Assert.True(refused.IsError);
        return McpClientCalls.CodesOf(refused);
    }

    private static Dictionary<string, object?> Answers(long round, params object[] answers) => McpClientCalls.Args(new { answers = new { attachmentId = round, answers } });

    private Task AnswerAsync(long round, params object[] answers) => _agent.CallOkAsync("answer_wizard_round", new { answers = new { attachmentId = round, answers } });

    private async Task<string> TryAnswerAsync(long round, params object[] answers)
    {
        CallToolResult refused = await _agent.CallToolAsync("answer_wizard_round", Answers(round, answers), cancellationToken: Ct);
        Assert.True(refused.IsError);
        return McpClientCalls.CodesOf(refused);
    }

    /// <summary>What <paramref name="read" /> gives of each of Mona's answers, by question.</summary>
    private async Task<IEnumerable<string>> MineAsync(long round, Func<WizardReply, string> read) =>
        (await Rounds(_mona).GetFileAsync(round, Ct)).Replies.OrderBy(reply => reply.QuestionId, StringComparer.Ordinal).Select(read);

    private IWizardRoundService Rounds(TestWorkspace.Member member) => _workspace.Server.Api<IWizardRoundService>(member.Browser);

    private Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, InboxQueue queue) => _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);
}
