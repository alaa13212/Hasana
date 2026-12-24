using Hasana.Application.Activity;
using Hasana.Application.Deletion;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>Filling in and sending a Form, and the task it makes.</summary>
public sealed class FormSendingTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 14);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private FormCast _forms = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _forms = new FormCast(_cast);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Anyone_signed_in_opens_and_sends_an_open_form_of_a_private_project()
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long form = await _forms.OpenAsync(content => content.Introduction = "Say **what** it is for.", hidden);
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Gus Guest", (_cast.StudioId, TeamRole.Guest));

        foreach (TestWorkspace.Member sender in new[] { _cast.Omar, guest })
        {
            OpenFormView open = await _forms.Of(sender).GetOpenFormAsync(form, Ct);
            Assert.Equal(("Banner request", 2), (open.Name, open.Questions.Count));
            Assert.Contains("<strong>what</strong>", open.IntroductionHtml);

            long task = await _forms.SendAsync((sender, form, "A banner"));

            Assert.Null((await sender.Tasks.GetTaskAsync(task, Ct)).ProjectName);
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _forms.Of(sender).GetFormsAsync(hidden, Ct));
        }
    }

    [Fact]
    public async Task A_private_item_the_introduction_mentions_shows_as_private_to_a_sender_who_may_not_read_it()
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long secret = await _cast.Mona.QuickAddAsync(hidden, "Merge teams");
        long form = await _forms.OpenAsync(content => content.Introduction =
            $"[it]({new MentionLink(MentionKind.Task, secret).ToAddress()}) in [there]({new MentionLink(MentionKind.Project, hidden).ToAddress()})", hidden);

        string asReader = (await _forms.Of(_cast.Mona).GetOpenFormAsync(form, Ct)).IntroductionHtml;
        string asSender = (await _forms.Of(_cast.Omar).GetOpenFormAsync(form, Ct)).IntroductionHtml;

        Assert.Contains("Merge teams", asReader);
        Assert.Contains("Secret launch", asReader);
        Assert.Equal("<p dir=\"ltr\"><span class=\"mention mention-private\" data-kind=\"task\"></span> in <span class=\"mention mention-private\" data-kind=\"project\"></span></p>\n", asSender);
    }

    [Fact]
    public async Task Sending_makes_one_open_task_in_the_teams_Intake_with_the_sender_as_creator_and_Requester()
    {
        long form = await _forms.OpenAsync();

        long task = await _forms.SendAsync((_cast.Omar, form, "  A banner "), filling => filling.AnswerFor(FormAnswerPlace.RequestedDate)!.Date = TODAY.AddDays(9));

        TaskDetail detail = await _cast.Omar.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("A banner", WorkStatus.ToDo, "Omar Haddad", "Art", null), (detail.Name, detail.Status, detail.Requester!.Name, detail.AssigneeTeam!.Name, detail.Assignee));
        Assert.Equal((TODAY.AddDays(9), null, null, false, ""), (detail.RequestedDate, detail.DueDate, detail.SuggestedAssignee, detail.IsMilestone, detail.DescriptionHtml));
        IntakeRow row = Assert.Single(Assert.Single(await _cast.Workspace.Server.Api<IIntakeService>(_cast.Dina.Browser).GetIntakeAsync(new IntakeQuery { TeamId = _cast.ArtId }, Ct)).Tasks);
        Assert.Equal(task, row.Id);
        ProjectDetail project = await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId }, Ct);
        Assert.Equal([task], project.Sections.Single(section => section.Id is null).Tasks.Select(item => item.Id));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal([(task, form)], (await db.FormMadeTasks.ToListAsync(Ct)).Select(made => (made.TaskId, made.FormId)));
    }

    [Fact]
    public async Task Other_answers_go_into_the_description_each_under_its_question_in_bold_and_unanswered_ones_are_left_out()
    {
        long form = await _forms.OpenAsync(content => content.Questions.AddRange(
        [
            FormCast.Question(FormQuestionKind.Heading, "The banner"),
            FormCast.Question(FormQuestionKind.ShortText, "Which *channel*?"),
            FormCast.Question(FormQuestionKind.LongText, "What does it say?"),
            FormCast.Question(FormQuestionKind.Number, "How wide?"),
            FormCast.Question(FormQuestionKind.Date, "When does the sale start?"),
            FormCast.Question(FormQuestionKind.ShortText, "Anything else?"),
        ]));

        long task = await _forms.SendAsync((_cast.Omar, form, "A banner"), filling =>
        {
            filling.Answers[3].Line = "# 1 <web> & *app*";
            filling.Answers[4].Text = "Summer **sale**\n\n```\ncode";
            filling.Answers[5].Number = 1200.50m;
            filling.Answers[6].Date = TODAY.AddDays(-30);
            filling.Answers[7].Line = "  ";
        });

        Assert.Equal(
            """
            **Which \*channel\*?**

            \# 1 \<web\> \& \*app\*

            **What does it say?**

            Summer **sale**

            ```
            code
            ```

            **How wide?**

            1,200.5

            **When does the sale start?**

            2026-11-14
            """.ReplaceLineEndings("\n"), (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).Description);
    }

    [Fact]
    public async Task The_Intakes_lead_and_Dispatchers_are_told_and_a_sender_among_them_is_not()
    {
        long form = await _forms.OpenAsync();

        await _forms.SendAsync((_cast.Omar, form, "A banner"));
        await _forms.SendAsync((_cast.Dina, form, "A poster"));

        Assert.Equal((2, 1, 0, 0), (await ToldAsync(_cast.Sami), await ToldAsync(_cast.Dina), await ToldAsync(_cast.Omar), await ToldAsync(_cast.Lina)));

        Task<int> ToldAsync(TestWorkspace.Member member) => _cast.Workspace.ToldAsync(member, NoticeKind.LandedInIntake);
    }

    [Fact]
    public async Task People_and_tasks_a_long_answer_mentions_are_told_and_related_and_nobody_is_told_twice()
    {
        long other = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "The brief");
        long form = await _forms.OpenAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.LongText, "Who knows more?")));

        long task = await _forms.SendAsync((_cast.Mona, form, "A banner"), filling => filling.Answers[2].Text =
            $"[Omar]({new MentionLink(MentionKind.Person, _cast.Omar.Id).ToAddress()}) and [Sami]({new MentionLink(MentionKind.Person, _cast.Sami.Id).ToAddress()}) on [it]({new MentionLink(MentionKind.Task, other).ToAddress()})");

        Assert.Equal((1, 0), (await _cast.Workspace.ToldAsync(_cast.Omar, NoticeKind.MentionedYou), await _cast.Workspace.ToldAsync(_cast.Omar, NoticeKind.LandedInIntake)));
        Assert.Equal((0, 1), (await _cast.Workspace.ToldAsync(_cast.Sami, NoticeKind.MentionedYou), await _cast.Workspace.ToldAsync(_cast.Sami, NoticeKind.LandedInIntake)));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.True(await db.TaskActivities.AnyAsync(entry => entry.TaskId == task && entry.Kind == ActivityKind.RelatedTaskAdded && entry.TargetId == other, Ct));
    }

    [Fact]
    public async Task Every_missing_or_wrong_answer_is_refused_at_once_with_its_question()
    {
        long form = await _forms.OpenAsync(content => content.Questions.AddRange(
        [
            FormCast.RequiredQuestion(FormQuestionKind.LongText, "What does it say?"),
            FormCast.RequiredQuestion(FormQuestionKind.Number, "How wide?"),
            FormCast.RequiredQuestion(FormQuestionKind.Date, "When does the sale start?"),
            FormCast.Question(FormQuestionKind.ShortText, "Which channel?"),
            FormCast.Question(FormQuestionKind.Number, "How tall?"),
        ]));
        FormSubmission sent = await _forms.AnswerAsync((_cast.Omar, form, " "), filling =>
        {
            filling.AnswerFor(FormAnswerPlace.RequestedDate)!.Date = TODAY.AddDays(-1);
            filling.Answers[5].Line = new string('a', QuestionAnswer.MAX_LINE_LENGTH + 1);
            filling.Answers[6].Number = 3;
        });
        sent.Answers[^1].Text = "three";

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => _forms.Of(_cast.Omar).SendAsync(sent, Ct));

        Assert.Equal(
            [
                ("What do you need?", Refusal.MissingAnswer),
                ("When do you need it?", Refusal.RequestedDateInPast),
                ("What does it say?", Refusal.MissingAnswer),
                ("How wide?", Refusal.MissingAnswer),
                ("When does the sale start?", Refusal.MissingAnswer),
                ("Which channel?", Refusal.AnswerTooLong),
                ("How tall?", Refusal.UnreadableAnswer),
            ],
            refused.Answers.Select(answer => (answer.Question, answer.Reason)));
        Assert.Equal(Refusal.MissingAnswer, refused.Reason);
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.False(await db.FormMadeTasks.AnyAsync(Ct));
    }

    [Fact]
    public async Task An_answer_given_twice_or_to_a_question_the_form_does_not_have_is_refused()
    {
        long form = await _forms.OpenAsync();
        FormSubmission sent = await _forms.AnswerAsync((_cast.Omar, form, "A banner"));
        sent.Answers.Add(new SubmittedAnswer { QuestionId = sent.Answers[0].QuestionId, Text = "Another" });
        sent.Answers.Add(new SubmittedAnswer { QuestionId = TestWorkspace.UNKNOWN_ID, Text = "What?" });

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => _forms.Of(_cast.Omar).SendAsync(sent, Ct));

        Assert.Equal([(TestWorkspace.UNKNOWN_ID, "", Refusal.UnreadableAnswer), (sent.Answers[0].QuestionId, "What do you need?", Refusal.UnreadableAnswer)],
            refused.Answers.Select(answer => (answer.QuestionId, answer.Question, answer.Reason)));
    }

    [Fact]
    public async Task Today_is_no_past_date_and_the_date_may_be_required_or_taken_off()
    {
        long form = await _forms.OpenAsync(content => content.Questions[1].IsRequired = true);

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingAnswer, () => _forms.SendAsync((_cast.Omar, form, "A banner")));
        await _forms.SendAsync((_cast.Omar, form, "A banner"), filling => filling.AnswerFor(FormAnswerPlace.RequestedDate)!.Date = TODAY);
        await _forms.ChangeAsync(form, content => content.Questions.RemoveAt(1));

        long task = await _forms.SendAsync((_cast.Omar, form, "A poster"));

        Assert.Null((await _cast.Omar.Tasks.GetTaskAsync(task, Ct)).RequestedDate);
    }

    [Fact]
    public async Task Answers_longer_together_than_a_description_are_refused()
    {
        long form = await _forms.OpenAsync(content => content.Questions.AddRange([FormCast.Question(FormQuestionKind.LongText, "One"), FormCast.Question(FormQuestionKind.LongText, "Two")]));

        await TestWorkspace.AssertRefusedAsync(Refusal.AnswersTooLong, () => _forms.SendAsync((_cast.Omar, form, "A banner"), filling =>
        {
            filling.Answers[2].Text = new string('a', TaskItem.MAX_DESCRIPTION_LENGTH - 10);
            filling.Answers[3].Text = new string('b', 100);
        }));
    }

    [Fact]
    public async Task Answers_to_an_earlier_version_of_the_form_are_refused_but_opening_it_again_changes_no_version()
    {
        long form = await _forms.OpenAsync();
        FormSubmission sent = await _forms.AnswerAsync((_cast.Omar, form, "A banner"));
        await SetOpenAsync(form, false);
        await SetOpenAsync(form, true);
        await _forms.Of(_cast.Omar).SendAsync(sent, Ct);

        await _forms.ChangeAsync(form, content => content.Questions[0].Label = "What is it?");

        await TestWorkspace.AssertRefusedAsync(Refusal.FormChanged, () => _forms.Of(_cast.Omar).SendAsync(sent, Ct));
    }

    [Fact]
    public async Task A_closed_form_and_one_of_a_completed_archived_or_deleted_project_take_nothing()
    {
        long form = await _forms.OpenAsync();
        FormSubmission sent = await _forms.AnswerAsync((_cast.Omar, form, "A banner"));

        await SetOpenAsync(form, false);
        await AssertClosedAsync();
        await SetOpenAsync(form, true);

        await _cast.Workspace.Server.Api<IStatusUpdateService>(_cast.Mona.Browser).PostAsync(
            new NewStatusUpdateForm { ProjectId = _cast.ProjectId, Value = StatusUpdateValue.Complete, Title = "Done", CurrentProgress = "Shipped" }, Ct);
        await AssertClosedAsync();
        Assert.Empty((await _forms.Of(_cast.Mona).GetFormsAsync(_cast.ProjectId, Ct)).Forms);
        Assert.Single((await _forms.Of(_cast.Dina).GetFormsAsync(_cast.ProjectId, Ct)).Forms);
        await _cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = _cast.ProjectId }, Ct);

        await _cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = _cast.ProjectId, IsArchived = true }, Ct);
        await AssertClosedAsync();
        await _cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = _cast.ProjectId }, Ct);
        await _forms.Of(_cast.Omar).SendAsync(sent, Ct);

        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Sami.Browser).DeleteProjectAsync(_cast.ProjectId, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => _forms.Of(_cast.Omar).SendAsync(sent, Ct));

        async Task AssertClosedAsync()
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => _forms.Of(_cast.Omar).GetOpenFormAsync(form, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => _forms.Of(_cast.Omar).SendAsync(sent, Ct));
        }
    }

    [Fact]
    public async Task A_form_closed_while_answers_are_on_their_way_takes_them_or_refuses_them_whole()
    {
        long form = await _forms.OpenAsync();
        FormSubmission sent = await _forms.AnswerAsync((_cast.Omar, form, "A banner"));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_cast.ProjectId} FOR UPDATE", Ct);
        await db.Database.ExecuteSqlAsync($"UPDATE forms SET is_open = false WHERE id = {form}", Ct);

        Task<Refusal?> sending = TestWorkspace.OutcomeAsync(() => _forms.Of(_cast.Omar).SendAsync(sent, Ct));
        await _cast.Workspace.WaitForBlockedAsync(1);
        await held.CommitAsync(Ct);

        Assert.Equal(Refusal.FormClosed, await sending);
        Assert.False(await db.FormMadeTasks.AnyAsync(Ct));
    }

    [Fact]
    public async Task The_tasks_history_names_the_form_to_its_projects_readers_and_the_sender_alone()
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long form = await _forms.OpenAsync(projectId: hidden);
        long task = await _forms.SendAsync((_cast.Omar, form, "A banner"));
        TestWorkspace.Member follower = await _cast.Workspace.AddPersonAsync("Huda Karim");
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            db.TaskFollowers.Add(new TaskFollower { TaskId = task, PersonId = follower.Id });
            await db.SaveChangesAsync(Ct);
        }

        await AssertNamedAsync();
        await SetOpenAsync(form, false);
        await AssertNamedAsync();

        async Task AssertNamedAsync()
        {
            Assert.Equal(("Omar Haddad", "Banner request"), await MadeAsync(_cast.Mona));
            Assert.Equal(("Omar Haddad", "Banner request"), await MadeAsync(_cast.Omar));
            Assert.Equal(("Omar Haddad", null), await MadeAsync(follower));
        }

        async Task<(string, string?)> MadeAsync(TestWorkspace.Member reader)
        {
            ActivityView made = (await _cast.Workspace.Server.Api<ITaskActivityService>(reader.Browser).GetActivityAsync(task, Ct)).Single(entry => entry.Kind == ActivityKind.CreatedThroughForm);
            return (made.Actor.Name, made.To);
        }
    }

    [Fact]
    public async Task The_text_for_after_sending_comes_with_the_task_it_made()
    {
        long form = await _forms.OpenAsync(content => content.AfterSending = "Thank you.");

        SentForm sent = await _forms.Of(_cast.Omar).SendAsync(await _forms.AnswerAsync((_cast.Omar, form, "A banner")), Ct);

        Assert.Equal(("Thank you.", "A banner"), (sent.AfterSending, (await _cast.Omar.Tasks.GetTaskAsync(sent.TaskId, Ct)).Name));
    }

    private Task SetOpenAsync(long form, bool isOpen) => _forms.Of(_cast.Dina).SetOpenAsync(new FormOpenForm { FormId = form, IsOpen = isOpen }, Ct);
}
