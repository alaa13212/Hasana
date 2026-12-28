using System.Net;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Forms;
using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>A Form of the Art team filled in on a task of the Store team, which Huda leads, as Art is assigned.</summary>
public sealed class TaskFormTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 14);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private FormCast _forms = null!;
    private TestWorkspace.Member _huda = null!;
    private long _storeId;
    private long _shopId;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _forms = new FormCast(_cast);
        _storeId = await _cast.Workspace.CreateTeamAsync("Store");
        _huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_storeId, TeamRole.Lead));
        _shopId = await _huda.CreateProjectAsync("Shop", _storeId);
        _task = await _huda.QuickAddAsync(_shopId, "Poster for the window");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task The_answers_go_on_the_same_task_which_keeps_its_name_and_project_and_lands_in_the_Intake()
    {
        long web = await AddSectionAsync("Web");
        long channel = await AddFieldAsync("Channel");
        await _cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = _cast.ProjectId, Name = "Rush" }, Ct);
        long rush = (await _cast.Mona.Tags.GetProjectTagsAsync(_cast.ProjectId, Ct)).Single().Id;
        long form = await OfferAsync(content =>
        {
            content.SectionId = web;
            FormQuestionForm urgent = FormCast.Choice((FormQuestionKind.SingleChoice, "How urgent?"), "Very");
            urgent.Options = [urgent.Options[0] with { TagId = rush }];
            FormQuestionForm files = FormCast.Question(FormQuestionKind.Files, "Any pictures?");
            files.Fills = FormAnswerPlace.Attachments;
            content.Questions.AddRange([Linked(channel), urgent, files]);
        });
        await _huda.DescribeAsync(_task, "It is dark after six.\n\n```\ncode");

        SentForm sent = await SendAsync(form, filling =>
        {
            filling.AnswerFor(FormAnswerPlace.RequestedDate)!.Date = TODAY.AddDays(9);
            filling.AnswerFor(FormAnswerPlace.CustomField)!.Line = "Print";
            FormCast.Pick(filling.Answers[2], 0);
            filling.Answers[3].Files = [new AnswerFile("The brief", Url: "https://example.com/brief")];
        });

        Assert.Equal((_task, "Thank you."), (sent.TaskId, sent.AfterSending));
        TaskDetail detail = await _cast.Sami.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Poster for the window", "Shop", "Huda Karim", "Art", null), (detail.Name, detail.ProjectName, detail.Requester!.Name, detail.AssigneeTeam!.Name, detail.Assignee));
        Assert.Equal("It is dark after six.\n\n```\ncode\n```\n\n**How urgent?**\n\nVery", detail.Description);
        Assert.Equal((TODAY.AddDays(9), null), (detail.RequestedDate, detail.DueDate));
        Assert.Equal([("Shop", null), ("Spring release", "Web")], detail.Homes.Select(home => (home.ProjectName, home.SectionName)).Order());
        Assert.Equal("Print", detail.Fields.Single(field => field.FieldId == channel).Text);
        Assert.Equal(["Rush"], detail.Tags.Select(tag => tag.Name));
        Assert.Equal(["The brief"], detail.Attachments!.Select(file => file.Name));
        Assert.Equal([_task], (await IntakeAsync()).Select(row => row.Id));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal([(_task, form)], (await db.FilledForms.ToListAsync(Ct)).Select(filled => (filled.TaskId, filled.FormId)));
        Assert.Equal(1, await db.Tasks.CountAsync(Ct));
    }

    [Fact]
    public async Task The_question_for_the_name_is_not_asked_and_a_sender_with_nothing_to_say_leaves_the_description()
    {
        long form = await OfferAsync();
        await _huda.DescribeAsync(_task, "It is dark after six.");

        OpenFormView open = await ReadAsync(form);
        await SendAsync(form);

        Assert.Equal([FormAnswerPlace.RequestedDate], open.Questions.Select(question => question.Fills));
        Assert.Equal("It is dark after six.", (await _huda.Tasks.GetTaskAsync(_task, Ct)).Description);
        Assert.Single(await HistoryAsync(_huda), entry => entry.Kind == ActivityKind.DescriptionChanged);
    }

    [Fact]
    public async Task An_answer_replaces_the_value_a_field_has_the_history_keeps_the_old_one_and_no_answer_changes_nothing()
    {
        long channel = await AddFieldAsync("Channel");
        long size = await AddFieldAsync("Size");
        long form = await OfferAsync(content =>
        {
            foreach (long field in new[] { channel, size })
            {
                FormQuestionForm question = FormCast.Question(FormQuestionKind.ShortText, $"Field {field}");
                (question.Fills, question.CustomFieldId) = (FormAnswerPlace.CustomField, field);
                content.Questions.Add(question);
            }
        });
        await SendAsync(form, filling => (filling.Answers[1].Line, filling.Answers[2].Line) = ("Print", "A3"));
        await _cast.Dina.AssignAsync(_task, _cast.Mona.Id);

        await Of(_cast.Mona).SendAsync(await AnswerAsync((form, _cast.Mona, _task), filling => filling.Answers[1].Line = "Web"), Ct);

        TaskDetail detail = await _cast.Sami.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(["Web", "A3"], detail.Fields.Select(field => field.Text));
        Assert.Equal([("Channel", "Print", "Web"), ("Size", null, "A3"), ("Channel", null, "Print")],
            (await HistoryAsync(_cast.Sami)).Where(entry => entry.Kind == ActivityKind.FieldSet).Select(entry => (entry.From!, entry.Replaced, entry.To!)));
    }

    [Fact]
    public async Task A_Requester_the_task_has_stays_and_settles_the_Requested_date()
    {
        long form = await OfferAsync(content => content.Questions[1].IsRequired = true);
        await _huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = TODAY.AddDays(-3) }, Ct);
        FilledTask own = (await ReadAsync(form)).Task!.Value;
        await _huda.AssignTeamAsync(_task, _cast.ArtId);
        await _cast.Dina.AssignAsync(_task, _cast.Mona.Id);

        OpenFormView settled = await ReadAsync(form, (_cast.Mona, _task));
        TaskFormSubmission sent = await AnswerAsync((form, _cast.Mona, _task));
        sent.Answers.Answers.Add(new SubmittedAnswer { QuestionId = settled.Questions.Single().Id, Date = TODAY.AddDays(20) });
        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => Of(_cast.Mona).SendAsync(sent, Ct));
        sent.Answers.Answers.Clear();
        await Of(_cast.Mona).SendAsync(sent, Ct);

        Assert.Equal([Refusal.RequestedDateNotAllowed], refused.Answers.Select(answer => answer.Reason));
        Assert.Equal((TODAY.AddDays(-3), false), (own.RequestedDate, own.IsDateSettled));
        Assert.Equal((TODAY.AddDays(-3), true), (settled.Task!.Value.RequestedDate, settled.Task.Value.IsDateSettled));
        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Huda Karim", TODAY.AddDays(-3), null), (detail.Requester!.Name, detail.RequestedDate, detail.Assignee));
    }

    [Fact]
    public async Task A_date_typed_before_someone_else_became_the_Requester_is_refused_and_the_other_answers_can_still_be_sent()
    {
        long form = await OfferAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.ShortText, "What size?")));
        OpenFormView opened = await ReadAsync(form);
        FormFilling earlier = new(opened, TODAY);
        (earlier.Answers[0].Date, earlier.Answers[1].Line) = (TODAY.AddDays(9), "A3");
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.Tasks.ExecuteUpdateAsync(task => task.SetProperty(item => item.RequesterId, _cast.Dina.Id), Ct);

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => Of(_huda).SendAsync(SubmissionOf(earlier), Ct));
        FormFilling latest = new(await ReadAsync(form), TODAY);
        latest.KeepAnswersOf(earlier);
        await Of(_huda).SendAsync(SubmissionOf(latest), Ct);

        Assert.Equal([("When do you need it?", Refusal.RequestedDateNotAllowed)], refused.Answers.Select(answer => (answer.Question, answer.Reason)));
        TaskDetail detail = await _huda.Tasks.GetTaskAsync(_task, Ct);
        Assert.Null(detail.RequestedDate);
        Assert.EndsWith("A3", detail.Description);
    }

    [Fact]
    public async Task A_date_left_as_the_task_had_it_does_not_undo_a_change_made_meanwhile()
    {
        long form = await OfferAsync(content => content.Questions[1].IsRequired = true);
        await SetDateAsync(TODAY.AddDays(3));
        FormFilling earlier = new(await ReadAsync(form), TODAY);
        await SetDateAsync(null);
        AnswersRefusedException cleared = await Assert.ThrowsAsync<AnswersRefusedException>(() => Of(_huda).SendAsync(SubmissionOf(earlier), Ct));
        await SetDateAsync(TODAY.AddDays(5));
        FormFilling latest = new(await ReadAsync(form), TODAY);
        latest.KeepAnswersOf(earlier);

        await Of(_huda).SendAsync(SubmissionOf(earlier), Ct);

        Assert.Equal([Refusal.MissingAnswer], cleared.Answers.Select(answer => answer.Reason));
        Assert.Equal(TODAY.AddDays(5), latest.Answers[0].Date);
        Assert.Equal(TODAY.AddDays(5), (await _huda.Tasks.GetTaskAsync(_task, Ct)).RequestedDate);

        Task SetDateAsync(DateOnly? date) => _huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = date }, Ct);
    }

    [Fact]
    public async Task The_date_the_task_has_may_be_past_but_another_past_one_is_refused()
    {
        long form = await OfferAsync();
        await _huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = TODAY.AddDays(-3) }, Ct);

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => SendAsync(form, filling => filling.Answers[0].Date = TODAY.AddDays(-2)));
        await SendAsync(form);

        Assert.Equal([Refusal.RequestedDateInPast], refused.Answers.Select(answer => answer.Reason));
        Assert.Single(await HistoryAsync(_huda), entry => entry.Kind == ActivityKind.RequestedDateChanged);
    }

    [Fact]
    public async Task A_task_in_the_forms_project_moves_to_the_section_picked_and_stays_where_none_is_named()
    {
        long web = await AddSectionAsync("Web");
        long doing = await AddSectionAsync("Doing");
        long plain = await OfferAsync();
        long picking = await OfferAsync(content =>
        {
            FormQuestionForm channel = FormCast.Choice((FormQuestionKind.SingleChoice, "Which channel?"), "Web");
            channel.IsSectionPicker = true;
            channel.Options = [channel.Options[0] with { SectionId = web }];
            content.Questions.Add(channel);
        });
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = _cast.ProjectId, SectionId = doing }, Ct);

        await SendAsync(plain);
        string? before = await SectionAsync();
        await Of(_cast.Mona).SendAsync(await AnswerAsync((picking, _cast.Mona, _task), filling => FormCast.Pick(filling.Answers[1], 0)), Ct);

        Assert.Equal(("Doing", "Web"), (before, await SectionAsync()));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal(new[] { plain, picking }.Order(), await db.FilledForms.Select(filled => filled.FormId).Order().ToListAsync(Ct));

        async Task<string?> SectionAsync() => (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Homes.Single(home => home.ProjectId == _cast.ProjectId).SectionName;
    }

    [Fact]
    public async Task A_subtask_is_listed_alone()
    {
        long form = await OfferAsync();
        long subtask = await _huda.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Print it" }, Ct);

        await Of(_huda).SendAsync(await AnswerAsync((form, _huda, subtask)), Ct);

        ProjectDetail project = await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId }, Ct);
        Assert.Equal([subtask], project.Sections.SelectMany(section => section.Tasks).Select(row => row.Id));
        Assert.Equal((_shopId, _task), (await _huda.Tasks.GetTaskAsync(subtask, Ct)) is var detail ? (detail.ProjectId, detail.ParentId!.Value) : default);
        Assert.Null((await _huda.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam);
    }

    [Fact]
    public async Task A_person_picked_becomes_the_Suggested_assignee_even_one_the_sender_may_assign()
    {
        long form = await OfferAsync();
        TaskFormSubmission sent = await FillInAsync(form);
        sent.PersonId = _cast.Mona.Id;
        await Of(_huda).SendAsync(sent, Ct);
        long own = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "A banner");
        TaskFormSubmission ownSent = await AnswerAsync((form, _cast.Sami, own));
        ownSent.PersonId = _cast.Mona.Id;
        await Of(_cast.Sami).SendAsync(ownSent, Ct);

        foreach (long task in new[] { _task, own })
        {
            TaskDetail detail = await _cast.Sami.Tasks.GetTaskAsync(task, Ct);
            Assert.Equal((null, "Mona Al-Saud", "Art"), (detail.Assignee, detail.SuggestedAssignee!.Name, detail.AssigneeTeam!.Name));
        }
    }

    [Fact]
    public async Task Listing_a_private_task_where_more_people_read_it_waits_for_the_senders_word()
    {
        long secret = await _huda.CreateProjectAsync("Secret sale", (_storeId, ItemVisibility.Private));
        long task = await _huda.QuickAddAsync(secret, "Name the sale");
        long hidden = await _cast.Mona.CreateProjectAsync("Art requests", (_cast.ArtId, ItemVisibility.Private));
        long open = await OfferAsync();
        long closed = await OfferAsync(projectId: hidden);

        foreach (long form in new[] { open, closed })
        {
            Assert.True((await ReadAsync(form, (_huda, task))).Task!.Value.HasMoreReaders);
            Assert.False((await ReadAsync(form)).Task!.Value.HasMoreReaders);
            TaskFormSubmission unconfirmed = await AnswerAsync((form, _huda, task));
            await TestWorkspace.AssertRefusedAsync(Refusal.MoreReadersNotConfirmed, () => Of(_huda).SendAsync(unconfirmed, Ct));
        }

        Assert.Null((await _huda.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam);
        TaskFormSubmission confirmed = await AnswerAsync((closed, _huda, task));
        confirmed.HasConfirmedReaders = true;
        await Of(_huda).SendAsync(confirmed, Ct);
        Assert.Equal("Name the sale", (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).Name);
        Assert.False((await ReadAsync(closed, (_huda, task))).Task!.Value.HasMoreReaders);
    }

    [Fact]
    public async Task A_private_task_gains_no_readers_in_a_private_project_the_same_people_read()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long hidden = await _cast.Mona.CreateProjectAsync("Art requests", (_cast.ArtId, ItemVisibility.Private));
        long task = await _cast.Mona.QuickAddAsync(secret, "Name it");
        long form = await OfferAsync(projectId: hidden);
        Assert.False((await ReadAsync(form, (_cast.Sami, task))).Task!.Value.HasMoreReaders);

        await SaveAsync(new ProjectMember { ProjectId = hidden, PersonId = _cast.Omar.Id });

        Assert.True((await ReadAsync(form, (_cast.Sami, task))).Task!.Value.HasMoreReaders);
    }

    [Fact]
    public async Task Someone_who_reads_a_private_task_only_for_a_subtask_they_follow_gains_its_other_subtasks()
    {
        (long form, long task) = await OfferPrivatelyAsync();
        long followed = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Print it" }, Ct);
        long other = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Name the price" }, Ct);
        await SaveAsync(new TaskFollower { TaskId = followed, PersonId = _cast.Omar.Id });
        await _cast.Omar.Tasks.GetTaskAsync(task, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Tasks.GetTaskAsync(other, Ct));

        TaskFormSubmission sent = await AnswerAsync((form, _cast.Mona, task));
        await TestWorkspace.AssertRefusedAsync(Refusal.MoreReadersNotConfirmed, () => Of(_cast.Mona).SendAsync(sent, Ct));
        sent.HasConfirmedReaders = true;
        await Of(_cast.Mona).SendAsync(sent, Ct);

        Assert.Equal("Name the price", (await _cast.Omar.Tasks.GetTaskAsync(other, Ct)).Name);
    }

    // ReSharper disable AccessToDisposedClosure -- each change is awaited before the database is disposed.
    [Theory]
    [InlineData("nothing", true)]
    [InlineData("guest of its team", true)]
    [InlineData("member of the team assigned", true)]
    [InlineData("deactivated", false)]
    [InlineData("admin", false)]
    [InlineData("assignee", false)]
    [InlineData("requester", false)]
    [InlineData("follower", false)]
    [InlineData("follower of its parent", false)]
    [InlineData("project member", false)]
    [InlineData("member through another home", false)]
    [InlineData("lead above its team", false)]
    [InlineData("dispatcher of the team assigned", false)]
    [InlineData("reviewer", false)]
    [InlineData("decider", false)]
    public async Task Only_someone_who_cannot_read_a_private_task_already_counts_as_gaining_it(string standing, bool isGaining)
    {
        (long form, long parent) = await OfferPrivatelyAsync();
        long task = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Print it" }, Ct);
        long secret = (await _cast.Mona.Tasks.GetTaskAsync(parent, Ct)).ProjectId;
        long omar = _cast.Omar.Id;
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        IQueryable<TaskItem> asked = db.Tasks.Where(item => item.Id == task);
        await (standing switch
        {
            "nothing" => Task.CompletedTask,
            "guest of its team" => SeatAsync(_cast.ArtId, TeamRole.Guest),
            "member of the team assigned" => AssignStoreAsync(TeamRole.Member),
            "deactivated" => db.People.Where(person => person.Id == omar).ExecuteUpdateAsync(person => person.SetProperty(item => item.DeactivatedAt, DateTimeOffset.UnixEpoch), Ct),
            "admin" => db.People.Where(person => person.Id == omar).ExecuteUpdateAsync(person => person.SetProperty(item => item.IsWorkspaceAdmin, true), Ct),
            "assignee" => asked.ExecuteUpdateAsync(item => item.SetProperty(row => row.AssigneeId, omar), Ct),
            "requester" => asked.ExecuteUpdateAsync(item => item.SetProperty(row => row.RequesterId, omar), Ct),
            "follower" => SaveAsync(new TaskFollower { TaskId = task, PersonId = omar }),
            "follower of its parent" => SaveAsync(new TaskFollower { TaskId = parent, PersonId = omar }),
            "project member" => SaveAsync(new ProjectMember { ProjectId = secret, PersonId = omar }),
            "member through another home" => ListElsewhereAsync(),
            "lead above its team" => SeatAsync(_cast.StudioId, TeamRole.Lead),
            "dispatcher of the team assigned" => AssignStoreAsync(TeamRole.Dispatcher),
            "reviewer" => AskAsync(() => _cast.Mona.RequestApprovalAsync(task, _cast.Omar)),
            "decider" => AskAsync(() => _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which size?", DeciderId = omar }, Ct)),
            _ => throw new ArgumentOutOfRangeException(nameof(standing), standing, null),
        });

        Assert.Equal(isGaining, (await ReadAsync(form, (_cast.Mona, task))).Task!.Value.HasMoreReaders);

        Task SeatAsync(long teamId, TeamRole role) => SaveAsync(new TeamMembership { TeamId = teamId, PersonId = omar, Role = role });

        async Task AssignStoreAsync(TeamRole role)
        {
            await db.TeamMemberships.Where(seat => seat.PersonId == _huda.Id).ExecuteDeleteAsync(Ct);
            await SeatAsync(_storeId, role);
            await asked.ExecuteUpdateAsync(item => item.SetProperty(row => row.AssigneeTeamId, _storeId), Ct);
        }

        async Task ListElsewhereAsync()
        {
            long elsewhere = await _cast.Mona.CreateProjectAsync("Secret sale", (_cast.ArtId, ItemVisibility.Private));
            await SaveAsync(new ProjectMember { ProjectId = elsewhere, PersonId = omar });
            await SaveAsync(new TaskHome { TaskId = task, ProjectId = elsewhere, Position = 1 });
        }

        async Task AskAsync(Func<Task> ask)
        {
            await SeatAsync(_cast.ArtId, TeamRole.Member);
            await ask();
            await db.TaskFollowers.Where(follower => follower.PersonId == omar).ExecuteDeleteAsync(Ct);
            await db.TeamMemberships.Where(seat => seat.PersonId == omar).ExecuteDeleteAsync(Ct);
        }
    }
    // ReSharper restore AccessToDisposedClosure

    [Fact]
    public async Task A_Private_project_lists_the_task_with_its_linked_answers_in_the_description_too()
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Art requests", (_cast.ArtId, ItemVisibility.Private));
        long channel = await _cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = hidden, Name = "Channel" }, Ct);
        long form = await OfferAsync(content => content.Questions.Add(Linked(channel)), hidden);

        await SendAsync(form, filling => filling.Answers[1].Line = "Print");

        TaskDetail seen = await _huda.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal("**Which channel?**\n\nPrint", seen.Description);
        Assert.Empty(seen.Fields);
        Assert.Equal("Print", (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Fields.Single(field => field.FieldId == channel).Text);
    }

    [Fact]
    public async Task An_answer_to_a_field_off_the_projects_list_goes_in_the_description_alone()
    {
        long channel = await AddFieldAsync("Channel");
        long form = await OfferAsync(content => content.Questions.Add(Linked(channel)));
        await _cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = channel }, Ct);

        await SendAsync(form, filling => filling.Answers[1].Line = "Print");

        TaskDetail detail = await _huda.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal("**Which channel?**\n\nPrint", detail.Description);
        Assert.DoesNotContain(detail.Fields, field => field.Text == "Print");
    }

    [Fact]
    public async Task A_file_uploaded_for_the_form_ends_on_the_task()
    {
        long form = await OfferAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Any pictures?")));
        AttachmentCalls files = new(_cast.Workspace, _huda);
        long file = await files.UploadAsync(new AttachmentPlace { FormId = form }, "hero.png");

        await SendAsync(form, filling => filling.Answers[1].Files = [new AnswerFile("hero.png", file)]);

        Assert.Equal([(file, "hero.png", "Huda Karim")], (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!.Select(item => (item.Id, item.Name, item.AddedBy!.Name)));
        Assert.Equal(HttpStatusCode.OK, await new AttachmentCalls(_cast.Workspace, _cast.Mona).DownloadStatusAsync(file));
        Assert.Contains(await HistoryAsync(_huda), entry => entry is { Kind: ActivityKind.AttachmentAdded, To: "hero.png" });
    }

    [Fact]
    public async Task A_closed_task_takes_no_answers()
    {
        long form = await OfferAsync();
        TaskFormSubmission sent = await FillInAsync(form);
        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotSentToTeam, () => Of(_huda).SendAsync(sent, Ct));

        TaskDetail detail = await _huda.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, 1), (detail.AssigneeTeam, detail.Homes.Count));
        Assert.DoesNotContain(ActivityKind.FormFilledIn, (await HistoryAsync(_huda)).Select(entry => entry.Kind));
    }

    [Fact]
    public async Task The_history_names_the_form_and_the_team_is_told_once_as_for_any_assignment()
    {
        long form = await OfferAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.LongText, "Who knows more?")));

        await SendAsync(form, filling => filling.Answers[1].Text = $"{Mention(_cast.Omar)} and {Mention(_cast.Sami)}");

        ActivityView filled = (await HistoryAsync(_cast.Mona)).Single(entry => entry.Kind == ActivityKind.FormFilledIn);
        Assert.Equal(("Huda Karim", "Banner request"), (filled.Actor.Name, filled.To));
        Assert.Contains(ActivityKind.AssignedToTeam, (await HistoryAsync(_cast.Mona)).Select(entry => entry.Kind));
        Assert.Equal((1, 0), await ToldAsync(_cast.Sami));
        Assert.Equal((1, 0), await ToldAsync(_cast.Dina));
        Assert.Equal((0, 1), await ToldAsync(_cast.Omar));
        Assert.Equal((0, 0), await ToldAsync(_huda));

        async Task<(int Landed, int Mentioned)> ToldAsync(TestWorkspace.Member member) =>
            (await _cast.Workspace.ToldAsync(member, NoticeKind.LandedInIntake), await _cast.Workspace.ToldAsync(member, NoticeKind.MentionedYou));

        static string Mention(TestWorkspace.Member member) => $"[someone]({new MentionLink(MentionKind.Person, member.Id).ToAddress()})";
    }

    [Fact]
    public async Task Forms_are_offered_only_for_an_assignment_that_lands_in_their_teams_Intake()
    {
        long form = await OfferAsync();
        await _forms.OpenAsync();
        long milestone = await _huda.QuickAddAsync(_shopId, "Opening day");
        await _huda.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);

        Assert.Equal([(form, "Banner request", "Art")], (await OffersAsync(new AssignmentFormsQuery { TaskId = _task, TeamId = _cast.ArtId })).Select(offer => (offer.Id, offer.Name, offer.TeamName)));
        Assert.Equal([form], (await OffersAsync(new AssignmentFormsQuery { TaskId = _task, PersonId = _cast.Mona.Id, TeamId = _cast.ArtId })).Select(offer => offer.Id));
        Assert.Empty(await OffersAsync(new AssignmentFormsQuery { TaskId = _task, PersonId = _huda.Id }));
        Assert.Empty(await OffersAsync(new AssignmentFormsQuery { TaskId = _task, TeamId = _storeId }));
        Assert.Empty(await OffersAsync(new AssignmentFormsQuery { TaskId = milestone, TeamId = _cast.ArtId }));
        await _huda.AssignTeamAsync(_task, _cast.ArtId);
        Assert.Empty(await Of(_cast.Sami).GetAssignmentFormsAsync(new AssignmentFormsQuery { TaskId = _task, TeamId = _cast.ArtId }, Ct));

        Task<IReadOnlyList<OfferedForm>> OffersAsync(AssignmentFormsQuery query) => Of(_huda).GetAssignmentFormsAsync(query, Ct);
    }

    [Fact]
    public async Task A_refused_sending_leaves_the_task_as_it_was()
    {
        long form = await OfferAsync(content => content.Questions.Add(FormCast.RequiredQuestion(FormQuestionKind.ShortText, "What size?")));
        TaskFormSubmission empty = await FillInAsync(form);
        TaskFormSubmission full = await FillInAsync(form, filling => filling.Answers[1].Line = "A3");

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingAnswer, () => Of(_huda).SendAsync(empty, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => Of(_cast.Omar).SendAsync(full, Ct));
        await _huda.DescribeAsync(_task, new string('a', TaskItem.MAX_DESCRIPTION_LENGTH));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoRoomForAnswers, () => Of(_huda).SendAsync(full, Ct));
        await _huda.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = _task, IsMilestone = true }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.MilestoneNotForIntake, () => Of(_huda).SendAsync(full, Ct));
        await _huda.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = _task }, Ct);
        await _forms.ChangeAsync(form, content => content.Name = "Poster request");
        await TestWorkspace.AssertRefusedAsync(Refusal.FormChanged, () => Of(_huda).SendAsync(full, Ct));
        await _forms.Of(_cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = form }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormNotOffered, () => Of(_huda).SendAsync(full, Ct));

        TaskDetail detail = await _huda.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, null, 1), (detail.AssigneeTeam, detail.Requester, detail.Homes.Count));
        Assert.DoesNotContain(ActivityKind.FormFilledIn, (await HistoryAsync(_huda)).Select(entry => entry.Kind));
    }

    [Fact]
    public async Task A_form_no_longer_offered_while_answers_are_on_their_way_takes_none()
    {
        long form = await OfferAsync();
        TaskFormSubmission sent = await FillInAsync(form);
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_cast.ProjectId} FOR UPDATE", Ct);
        await db.Database.ExecuteSqlAsync($"UPDATE forms SET is_offered = FALSE WHERE id = {form}", Ct);

        Task<Refusal?> sending = TestWorkspace.OutcomeAsync(() => Of(_huda).SendAsync(sent, Ct));
        await _cast.Workspace.WaitForBlockedAsync(1);
        await held.CommitAsync(Ct);

        Assert.Equal(Refusal.FormNotOffered, await sending);
        Assert.Null((await _huda.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam);
    }

    /// <summary>What Huda sends of <paramref name="filling" /> on the task.</summary>
    private TaskFormSubmission SubmissionOf(FormFilling filling) => new() { TaskId = _task, Answers = filling.ToSubmission() };

    /// <summary>A question whose answer fills the Custom field.</summary>
    private static FormQuestionForm Linked(long fieldId)
    {
        FormQuestionForm question = FormCast.Question(FormQuestionKind.ShortText, "Which channel?");
        (question.Fills, question.CustomFieldId) = (FormAnswerPlace.CustomField, fieldId);
        return question;
    }

    private async Task SaveAsync(object row)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        db.Add(row);
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>A Form offered in a Private project of Art that has Omar as a member, and a task of another Private project of Art.</summary>
    private async Task<(long Form, long Task)> OfferPrivatelyAsync()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long hidden = await _cast.Mona.CreateProjectAsync("Art requests", (_cast.ArtId, ItemVisibility.Private));
        await SaveAsync(new ProjectMember { ProjectId = hidden, PersonId = _cast.Omar.Id });
        return (await OfferAsync(projectId: hidden), await _cast.Mona.QuickAddAsync(secret, "Name it"));
    }

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(TestWorkspace.Member reader) => _cast.Workspace.Server.Api<ITaskActivityService>(reader.Browser).GetActivityAsync(_task, Ct);

    private Task<long> AddSectionAsync(string name) => _cast.Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _cast.ProjectId, Name = name }, Ct);

    private async Task<long> AddFieldAsync(string name) => await _cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _cast.ProjectId, Name = name }, Ct);

    private async Task<IReadOnlyList<IntakeRow>> IntakeAsync() =>
        (await _cast.Workspace.Server.Api<IIntakeService>(_cast.Dina.Browser).GetIntakeAsync(new IntakeQuery { TeamId = _cast.ArtId }, Ct)).SelectMany(group => group.Tasks).ToList();

    /// <summary>Has Dina open a Form of the Art team as <see cref="FormCast.OpenAsync" /> does, thanking its senders, and offer it.</summary>
    private async Task<long> OfferAsync(Action<FormContentForm>? change = null, long? projectId = null)
    {
        long form = await _forms.OpenAsync(content =>
        {
            content.AfterSending = "Thank you.";
            change?.Invoke(content);
        }, projectId);
        await _forms.Of(_cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = form, IsOffered = true }, Ct);
        return form;
    }

    private ITaskFormService Of(TestWorkspace.Member member) => _cast.Workspace.Server.Api<ITaskFormService>(member.Browser);

    /// <summary>The Form as Huda opens it for the task, or as another sender does or for another task.</summary>
    private async Task<OpenFormView> ReadAsync(long form, (TestWorkspace.Member Sender, long TaskId)? on = null) =>
        await Of(on?.Sender ?? _huda).GetFormAsync(new TaskFormQuery { TaskId = on?.TaskId ?? _task, Key = await _forms.KeyAsync(form) }, Ct);

    /// <summary>The Form filled in by Huda on the task.</summary>
    private Task<TaskFormSubmission> FillInAsync(long form, Action<FormFilling>? answer = null) => AnswerAsync((form, _huda, _task), answer);

    private async Task<TaskFormSubmission> AnswerAsync((long Form, TestWorkspace.Member Sender, long TaskId) on, Action<FormFilling>? answer = null)
    {
        FormFilling filling = new(await ReadAsync(on.Form, (on.Sender, on.TaskId)), DateOnly.MinValue);
        answer?.Invoke(filling);
        return new TaskFormSubmission { TaskId = on.TaskId, Answers = filling.ToSubmission() };
    }

    private async Task<SentForm> SendAsync(long form, Action<FormFilling>? answer = null) => await Of(_huda).SendAsync(await FillInAsync(form, answer), Ct);
}
