using System.Net;
using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Extensions;
using Hasana.Application.Forms;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>Forms open to anyone with their link: who may open them, what they show and ask without an account, and the Outside requests they make.</summary>
public sealed class PublicFormTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private const string NADA_EMAIL = "nada@client.example";

    private static readonly SentContact NADA = new("Nada Karim", NADA_EMAIL);

    /// <summary>Public forms as someone without an account calls them.</summary>
    private IPublicFormService Outside => Cast.Workspace.Server.Api<IPublicFormService>();

    private IOrganisationSettingsService Settings => Cast.Workspace.Server.Api<IOrganisationSettingsService>(Cast.Workspace.Admin.Browser);

    [Fact]
    public async Task Public_forms_are_off_until_a_workspace_admin_allows_them_and_every_change_is_listed()
    {
        long id = await Forms.OpenAsync();
        Assert.False((await Settings.GetAsync(Ct)).CanOpenFormsToAnyone);
        Assert.False((await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).CanOpenToAnyone);
        await TestWorkspace.AssertRefusedAsync(Refusal.PublicFormsOff, () => Forms.SetAudienceAsync(id, FormAudience.Anyone));

        await AllowAsync(true);
        await Forms.SetAudienceAsync(id, FormAudience.Anyone);

        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal((FormAudience.Anyone, true), (form.Audience, form.CanOpenToAnyone));
        SettingChange change = (await Settings.GetChangesAsync(Ct))[0];
        Assert.Equal((OrganisationSetting.PublicForms, "False", "True"), (change.Setting, change.From.Single(), change.To.Single()));
    }

    [Fact]
    public async Task With_public_forms_off_a_form_open_to_anyone_asks_people_to_sign_in_and_is_public_again_once_they_are_on()
    {
        long id = await OpenToAnyoneAsync();
        Guid key = await Forms.KeyAsync(id);
        PublicFormSubmission filled = await FillAsync(key);

        await AllowAsync(false);

        await TestWorkspace.AssertRefusedAsync(Refusal.FormNeedsSignIn, () => Outside.GetPublicFormAsync(key, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormNeedsSignIn, () => Outside.SendPublicFormAsync(filled, Ct));
        Assert.Equal("Banner request", (await Forms.ReadAsync(Cast.Omar, id)).Name);

        await AllowAsync(true);
        Assert.Equal("Banner request", (await Outside.GetPublicFormAsync(key, Ct)).Form.Name);
    }

    [Fact]
    public async Task Only_a_workspace_admin_reads_how_many_forms_become_public_and_those_that_take_no_answers_are_not_counted()
    {
        await OpenToAnyoneAsync();
        await OpenToAnyoneAsync();
        await Forms.OpenAsync();
        await Forms.SetAudienceAsync(await OpenToAnyoneAsync(), FormAudience.Nobody);
        long archived = await Cast.Mona.CreateProjectAsync("Old launch", Cast.ArtId);
        await OpenToAnyoneAsync(projectId: archived);
        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = archived, IsArchived = true }, Ct);
        await AllowAsync(false);

        Assert.Equal(2, await Settings.CountFormsOpenToAnyoneAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin,
            () => Cast.Workspace.Server.Api<IOrganisationSettingsService>(Cast.Sami.Browser).CountFormsOpenToAnyoneAsync(Ct));
    }

    [Fact]
    public async Task Only_a_form_that_sends_to_its_own_team_or_nobody_opens_to_anyone_and_then_stays_so()
    {
        await AllowAsync(true);
        long film = await Cast.Workspace.CreateTeamAsync("Film");
        long id = await Forms.OpenAsync(content => content.Target = new FormTarget(film));

        await TestWorkspace.AssertRefusedAsync(Refusal.PublicFormTargetNotAllowed, () => Forms.SetAudienceAsync(id, FormAudience.Anyone));

        foreach (FormTarget allowed in new[] { FormTarget.OWN_INTAKE, FormTarget.NOBODY })
        {
            await Forms.SetAudienceAsync(id, FormAudience.Organisation);
            await Forms.ChangeAsync(id, content => content.Target = allowed);
            await Forms.SetAudienceAsync(id, FormAudience.Anyone);
            await TestWorkspace.AssertRefusedAsync(Refusal.PublicFormTargetNotAllowed, () => Forms.ChangeAsync(id, content => content.Target = new FormTarget(film)));
            Assert.Equal(allowed, (await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).Target);
        }

        await AllowAsync(false);
        await TestWorkspace.AssertRefusedAsync(Refusal.PublicFormTargetNotAllowed, () => Forms.ChangeAsync(id, content => content.Target = new FormTarget(film)));
    }

    [Fact]
    public async Task Opening_to_anyone_and_pointing_elsewhere_at_the_same_moment_never_both_happen()
    {
        await AllowAsync(true);
        long film = await Cast.Workspace.CreateTeamAsync("Film");
        long id = await Forms.OpenAsync();
        FormContentForm elsewhere = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(id, Ct));
        elsewhere.Target = new FormTarget(film);

        Refusal?[] outcomes = new Refusal?[2];
        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE",
            async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => Forms.SetAudienceAsync(id, FormAudience.Anyone)),
            async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Sami).SaveFormAsync(elsewhere, Ct)));

        Assert.Equal([null, Refusal.PublicFormTargetNotAllowed], outcomes.Order());
    }

    [Fact]
    public async Task Replacing_the_link_stops_the_old_one_at_once_for_everyone_and_Project_activity_says_so_without_it()
    {
        long id = await OpenToAnyoneAsync();
        Guid old = await Forms.KeyAsync(id);
        PublicFormSubmission filled = await FillAsync(old);

        Guid replaced = await Forms.Of(Cast.Dina).ReplaceLinkAsync(id, Ct);

        Assert.NotEqual(old, replaced);
        Assert.Equal(replaced, await Forms.KeyAsync(id));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Outside.GetPublicFormAsync(old, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Outside.SendPublicFormAsync(filled, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => Forms.Of(Cast.Omar).GetOpenFormAsync(old, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => Forms.Of(Cast.Omar).SendAsync(filled.Answers, Ct));
        Assert.Equal("Banner request", (await Outside.GetPublicFormAsync(replaced, Ct)).Form.Name);
        Assert.Equal("Banner request", (await Forms.Of(Cast.Omar).GetOpenFormAsync(replaced, Ct)).Name);

        IReadOnlyList<ProjectActivityView> activity = await Cast.Workspace.Server.Api<IProjectOverviewService>(Cast.Mona.Browser).GetActivityAsync(Cast.ProjectId, Ct);
        Assert.Equal([ProjectActivityKind.FormLinkReplaced, ProjectActivityKind.FormOpenedToAnyone], activity.Take(2).Select(entry => entry.Kind));
        string told = JsonSerializer.Serialize(activity);
        Assert.DoesNotContain(old.ToString(), told);
        Assert.DoesNotContain(replaced.ToString(), told);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => Forms.Of(Cast.Mona).ReplaceLinkAsync(id, Ct));
    }

    [Theory]
    [InlineData(ContactAsk.Required, "", "nada@client.example", Refusal.MissingName)]
    [InlineData(ContactAsk.Required, "Nada", "", Refusal.InvalidEmail)]
    [InlineData(ContactAsk.Required, "Nada", "nada at client", Refusal.InvalidEmail)]
    [InlineData(ContactAsk.Optional, "", "nada at client", Refusal.InvalidEmail)]
    [InlineData(ContactAsk.Optional, "", "", null)]
    [InlineData(ContactAsk.NotAsked, "", "nada at client", null)]
    public async Task Name_and_email_are_asked_for_as_the_editor_chose_and_the_email_only_has_to_look_like_one(ContactAsk ask, string name, string email, Refusal? refused)
    {
        long id = await OpenToAnyoneAsync(content => (content.NameAsk, content.EmailAsk) = (ask, ask));
        Guid key = await Forms.KeyAsync(id);
        PublicFormView form = await Outside.GetPublicFormAsync(key, Ct);
        PublicFormSubmission filled = await FillAsync(key);
        filled.Contact = new SentContact(name, email);

        Assert.Equal((ask, ask), (form.NameAsk, form.EmailAsk));
        Assert.Equal(refused, await TestWorkspace.OutcomeAsync(() => Outside.SendPublicFormAsync(filled, Ct)));
    }

    [Fact]
    public async Task A_form_starts_asking_for_both_and_changing_that_makes_answers_given_before_out_of_date()
    {
        long id = await OpenToAnyoneAsync();
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(id));
        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal((ContactAsk.Required, ContactAsk.Required), (form.NameAsk, form.EmailAsk));

        await Forms.ChangeAsync(id, content => content.EmailAsk = ContactAsk.NotAsked);

        await TestWorkspace.AssertRefusedAsync(Refusal.FormChanged, () => Outside.SendPublicFormAsync(filled, Ct));
    }

    [Fact]
    public async Task Sending_without_an_account_makes_an_Outside_request_with_no_Requester_and_the_name_and_email_on_top()
    {
        long id = await OpenToAnyoneAsync(content =>
        {
            content.AfterSending = "We answer within two days.";
            FormQuestionForm about = FormCast.Question(FormQuestionKind.LongText, "What is it about?");
            about.Fill(FormAnswerPlace.Description);
            content.Questions.Add(about);
            content.Questions.Add(FormCast.Question(FormQuestionKind.ShortText, "Which channel?"));
        });

        PublicFormReceipt receipt = await SendAsync(id, filling =>
        {
            filling.Answers[2].Text = "A **sale**";
            filling.Answers[3].Line = "Web";
        });

        Assert.Equal("We answer within two days.", receipt.AfterSending);
        TaskDetail task = await OnlyTaskAsync();
        Assert.Equal(("A banner", true, null, "Art", null), (task.Name, task.IsOutside, task.Requester, task.AssigneeTeam!.Name, task.Assignee));
        Assert.Empty(task.Followers);
        Assert.Equal("**Name**\n\nNada Karim\n\n**Email**\n\nnada@client.example\n\nA **sale**\n\n**Which channel?**\n\nWeb", task.StoredDescription);
        ActivityView made = (await Cast.Workspace.Server.Api<ITaskActivityService>(Cast.Dina.Browser).GetActivityAsync(task.Id, Ct)).Single(entry => entry.Kind == ActivityKind.CreatedThroughForm);
        Assert.Equal((ActorKind.Outside, null, false, "Banner request"), (made.Actor.Kind, made.Actor.Id, made.Actor.IsNamed, made.To));
        InboxItemView told = Assert.Single(await Cast.Workspace.Server.Api<IInboxService>(Cast.Dina.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.TaskId == task.Id);
        Assert.Equal((NoticeKind.LandedInIntake, ActorKind.Outside), (told.Kind, told.Actor.Kind));
        Assert.StartsWith("Outside ", told.Text);
    }

    [Fact]
    public async Task A_form_named_in_Arabic_heads_the_name_and_email_in_Arabic()
    {
        await SendAsync(await OpenToAnyoneAsync(content => content.Name = "طلب لافتة"));

        Assert.StartsWith("**الاسم**\n\nNada Karim\n\n**البريد الإلكتروني**\n\nnada@client.example", (await OnlyTaskAsync()).StoredDescription);
    }

    [Theory]
    [InlineData("Nada Karim", "Nada Karim - Banner request")]
    [InlineData("", "Banner request")]
    public async Task A_name_pattern_uses_the_typed_name(string typed, string expected)
    {
        long id = await OpenToAnyoneAsync(content =>
        {
            content.NameAsk = ContactAsk.Optional;
            content.NameByPattern();
            content.NameParts = [new FormNamePartForm(FormNamePartKind.Sender), new FormNamePartForm(FormNamePartKind.FormName)];
        });
        PublicFormFilling filling = new(await Outside.GetPublicFormAsync(await Forms.KeyAsync(id), Ct), DateOnly.MinValue);
        (filling.Contact.Name, filling.Contact.Email) = (typed, NADA_EMAIL);
        filling.Answers.Answers[0].Line = "A banner";

        await Outside.SendPublicFormAsync(filling.ToSubmission(), Ct);

        Assert.Equal(expected, (await OnlyTaskAsync()).Name);
    }

    [Fact]
    public async Task A_public_form_that_assigns_nobody_tells_the_owning_teams_lead_and_Dispatchers()
    {
        await SendAsync(await OpenToAnyoneAsync(content => content.Target = FormTarget.NOBODY));

        TaskDetail task = await OnlyTaskAsync();
        Assert.Equal((null, null, true), (task.AssigneeTeam, task.Requester, task.IsOutside));
        foreach (TestWorkspace.Member told in new[] { Cast.Sami, Cast.Dina })
            Assert.Equal(1, await Cast.Workspace.ToldAsync(told, NoticeKind.FormTaskUnassigned));
    }

    [Fact]
    public async Task Someone_signed_in_sends_a_public_form_as_themselves_and_whatever_name_they_give_is_left_out()
    {
        long id = await OpenToAnyoneAsync();
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(id));

        await Cast.Workspace.Server.Api<IPublicFormService>(Cast.Omar.Browser).SendPublicFormAsync(filled, Ct);

        TaskDetail task = await OnlyTaskAsync();
        Assert.Equal((false, "Omar Haddad", string.Empty), (task.IsOutside, task.Requester!.Name, task.StoredDescription));
    }

    [Fact]
    public async Task No_answer_of_the_public_endpoints_gives_away_the_team_the_project_a_person_or_the_task()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long secret = await Cast.Mona.QuickAddAsync(hidden, "Merge teams");
        long id = await OpenToAnyoneAsync(content =>
        {
            content.Introduction = $"[it]({new MentionLink(MentionKind.Task, secret).ToAddress()}) by [her]({new MentionLink(MentionKind.Person, Cast.Mona.Id).ToAddress()})";
            content.AfterSending = "Thank you.";
        }, hidden);
        Guid key = await Forms.KeyAsync(id);
        PublicFormView form = await Outside.GetPublicFormAsync(key, Ct);
        string shown = JsonSerializer.Serialize(form);
        PublicFormReceipt receipt = await Outside.SendPublicFormAsync(await FillAsync(key), Ct);

        foreach (string kept in new[] { "Secret launch", "Merge teams", "Mona", "Dina", "Art\"", "sign-in" })
            Assert.DoesNotContain(kept, shown);

        Assert.Contains("mention-private", form.Form.IntroductionHtml);
        Assert.Equal(new PublicFormReceipt("Thank you."), receipt);
        Assert.Equal([nameof(PublicFormReceipt.AfterSending)], typeof(PublicFormReceipt).GetProperties().Select(property => property.Name));
    }

    [Fact]
    public async Task A_closed_form_one_of_a_completed_or_archived_project_and_one_that_does_not_exist_answer_the_same()
    {
        long closed = await OpenToAnyoneAsync();
        Guid closedKey = await Forms.KeyAsync(closed);
        await Forms.SetAudienceAsync(closed, FormAudience.Nobody);
        long completed = await Cast.Mona.CreateProjectAsync("Done", Cast.ArtId);
        Guid completedKey = await Forms.KeyAsync(await OpenToAnyoneAsync(projectId: completed));
        await Cast.Workspace.Server.Api<IStatusUpdateService>(Cast.Mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = completed, Value = StatusUpdateValue.Complete, Title = "Shipped" }, Ct);
        await Cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = completed, IsCompleted = true }, Ct);
        long archived = await Cast.Mona.CreateProjectAsync("Old", Cast.ArtId);
        Guid archivedKey = await Forms.KeyAsync(await OpenToAnyoneAsync(projectId: archived));
        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = archived, IsArchived = true }, Ct);

        foreach (Guid key in new[] { closedKey, completedKey, archivedKey, Guid.NewGuid() })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Outside.GetPublicFormAsync(key, Ct));
            PublicFormSubmission sent = new() { Answers = new FormSubmission { Key = key }, Contact = NADA };
            await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Outside.SendPublicFormAsync(sent, Ct));
        }
    }

    [Fact]
    public async Task A_form_for_the_organisation_alone_asks_whoever_is_not_signed_in_to_sign_in()
    {
        Guid key = await Forms.KeyAsync(await Forms.OpenAsync());

        await TestWorkspace.AssertRefusedAsync(Refusal.FormNeedsSignIn, () => Outside.GetPublicFormAsync(key, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormNeedsSignIn, () => Outside.SendPublicFormAsync(new PublicFormSubmission { Answers = new FormSubmission { Key = key } }, Ct));
    }

    [Theory]
    [InlineData(FormAudience.Organisation, Refusal.FormNeedsSignIn)]
    [InlineData(FormAudience.Anyone, Refusal.MissingName)]
    public async Task Answers_sent_without_saying_who_sends_them_make_no_task(FormAudience audience, Refusal reason)
    {
        long id = await OpenToAnyoneAsync();
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(id));
        await Forms.SetAudienceAsync(id, audience);

        foreach (SentContact? contact in new[] { null, new SentContact(null, null) })
        {
            filled.Contact = contact;
            await TestWorkspace.AssertRefusedAsync(reason, () => Outside.SendPublicFormAsync(filled, Ct));
        }

        Assert.Empty(await TaskIdsAsync());
    }

    [Fact]
    public async Task Links_to_people_tasks_and_files_are_taken_out_of_a_long_answer_and_tell_nobody()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Merge teams");
        long id = await OpenToAnyoneAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.LongText, "Tell us more")));

        await SendAsync(id, filling => filling.Answers[2].Text =
            $"**Hello** [x]({new MentionLink(MentionKind.Person, Cast.Mona.Id).ToAddress()})[y]({new MentionLink(MentionKind.Task, task).ToAddress()})![z]({new MentionLink(MentionKind.Attachment, 1).ToAddress()}) there");

        long made = await NewestTaskIdAsync();
        Assert.EndsWith("**Tell us more**\n\n**Hello**  there", (await Cast.Dina.Tasks.GetTaskAsync(made, Ct)).StoredDescription);
        Assert.Equal(0, await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.MentionedYou));
        Assert.Equal(0, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).RelatedTasks?.ReadableCount ?? 0);
    }

    [Theory]
    [InlineData("[[x](hasana:person/5)](hasana:person/5)")]
    [InlineData("[a](hasana:task/2 [x](hasana:task/1))")]
    [InlineData("![![x](hasana:attachment/1)](hasana:attachment/1)")]
    [InlineData("![a](hasana:attachment/2 [x](hasana:attachment/1))")]
    [InlineData("[[[[x](hasana:person/5)](hasana:person/5)](hasana:person/5)](hasana:person/5)")]
    [InlineData("[y] [x](hasana:person/5)\n\n[[x](hasana:person/5)y]: hasana:person/5")]
    [InlineData("- [[x](hasana:person/5) ](hasana:person/5)")]
    [InlineData("- [ ] [y]: hasana:person/5\n\n[y]")]
    [InlineData("[x](\fhasana:person/5)")]
    [InlineData("\\\\[[x](hasana:person/5)](hasana:person/5)")]
    public async Task No_link_to_anything_in_Hasana_is_left_whatever_was_written(string written) => await AssertNoLinksLeftAsync(written);

    [Fact]
    public async Task No_link_to_anything_in_Hasana_is_left_in_text_that_is_nested_or_tangled()
    {
        const int DEPTH = 1_000;
        await AssertNoLinksLeftAsync(string.Concat(Enumerable.Repeat("[", DEPTH)) + "x" + string.Concat(Enumerable.Repeat("](hasana:person/5)", DEPTH)));
        await AssertNoLinksLeftAsync($"`[x](hasana:person/5)` [[x](hasana:person/5)](hasana:person/5) {string.Concat(Enumerable.Repeat("[a](", 10_000))}");
    }

    [Fact]
    public async Task Answers_that_come_to_too_long_a_description_are_refused_without_waiting_for_the_project()
    {
        PublicFormSubmission filled = await FillLongAsync($"[[x](hasana:person/5)](hasana:person/5)\n\n```\n{new string('[', 55_000)}", "Thanks");
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE", Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.AnswersTooLong, () => Outside.SendPublicFormAsync(filled, Ct).WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Ct));
    }

    [Fact]
    public async Task A_long_answer_that_takes_too_much_work_to_read_is_shown_as_typed_in_a_block_of_code_and_found()
    {
        string tangled = $"zebra ``` {string.Concat(Enumerable.Repeat("[a](", 10_000))}";

        await Outside.SendPublicFormAsync(await FillLongAsync(tangled, "**Kept**"), Ct);

        Assert.EndsWith($"**Tell us more**\n\n````\n{tangled}\n````\n\n**Anything else?**\n\n```\n**Kept**\n```", (await OnlyTaskAsync()).StoredDescription);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Contains("zebra", (await db.Tasks.SingleAsync(Ct)).SearchText);
    }

    [Fact]
    public async Task A_blank_answer_to_a_required_question_is_missing_beside_one_that_takes_too_much_work_to_read()
    {
        long id = await OpenToAnyoneAsync(content =>
        {
            FormQuestionForm required = FormCast.Question(FormQuestionKind.LongText, "Tell us more");
            required.IsRequired = true;
            content.Questions.AddRange([required, FormCast.Question(FormQuestionKind.LongText, "Anything else?")]);
        });
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(id), filling => (filling.Answers[2].Text, filling.Answers[3].Text) = ("More", string.Concat(Enumerable.Repeat("[a](", 10_000))));
        filled.Answers.Answers.Single(answer => answer.Text == "More").Text = "  ";

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => Outside.SendPublicFormAsync(filled, Ct));

        Assert.Equal([("Tell us more", Refusal.MissingAnswer)], refused.Answers.Select(answer => (answer.Question, answer.Reason)));
    }

    [Fact]
    public async Task A_form_changed_or_closed_after_the_answers_were_read_takes_none_of_them()
    {
        long id = await OpenToAnyoneAsync();
        Guid key = await Forms.KeyAsync(id);
        (Refusal Reason, Func<Task> Change)[] changes =
        [
            (Refusal.FormChanged, () => Forms.ChangeAsync(id, content => content.Questions[0].Label = "What shall we make?")),
            (Refusal.FormChanged, () => Forms.ChangeAsync(id, content => content.EmailAsk = ContactAsk.NotAsked)),
            (Refusal.FormNeedsSignIn, () => Forms.SetAudienceAsync(id, FormAudience.Organisation)),
            (Refusal.FormClosed, () => Forms.SetAudienceAsync(id, FormAudience.Nobody)),
        ];
        foreach ((Refusal reason, Func<Task> change) in changes)
        {
            await Forms.SetAudienceAsync(id, FormAudience.Anyone);
            PublicFormSubmission filled = await FillAsync(key);

            (Refusal? First, Refusal? Second) outcome = await Cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE",
                (change, () => Outside.SendPublicFormAsync(filled, Ct)));

            Assert.Equal((null, reason), outcome);
        }

        Assert.Empty(await TaskIdsAsync());
    }

    [Fact]
    public async Task A_field_taken_off_the_list_after_the_answers_were_read_loses_none()
    {
        await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Brand" }, Ct);
        long brand;
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            brand = await db.CustomFields.Select(field => field.Id).SingleAsync(Ct);

        long id = await OpenToAnyoneAsync(content =>
        {
            FormQuestionForm asked = FormCast.Question(FormQuestionKind.ShortText, "Which brand?");
            asked.Fill(FormAnswerPlace.CustomField);
            asked.CustomFieldId = brand;
            content.Questions.Add(asked);
        });
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(id), filling => filling.Answers[2].Line = "Acme");

        await Cast.Workspace.WhileHeldAsync($"UPDATE custom_fields SET is_off_list = true WHERE id = {brand} AND (SELECT id FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE) IS NOT NULL",
            () => Outside.SendPublicFormAsync(filled, Ct));

        Assert.EndsWith("**Which brand?**\n\nAcme", (await OnlyTaskAsync()).StoredDescription);
    }

    [Fact]
    public async Task Someone_signed_in_who_must_still_add_an_authenticator_code_sends_nothing()
    {
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(await OpenToAnyoneAsync()));
        OrganisationSettingsForm form = (await Settings.GetAsync(Ct)).ToForm();
        form.IsAuthenticatorCodeRequired = true;
        await Settings.ChangeAsync(form, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.AuthenticatorCodeNotSet, () => Cast.Workspace.Server.Api<IPublicFormService>(Cast.Omar.Browser).SendPublicFormAsync(filled, Ct));
        await Outside.SendPublicFormAsync(filled, Ct);

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.True((await db.Tasks.SingleAsync(Ct)).IsOutside);
    }

    [Fact]
    public async Task A_question_for_files_takes_links_from_outside_and_no_file()
    {
        long id = await OpenToAnyoneAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Any pictures?")));
        long file = await new AttachmentCalls(Cast.Workspace, Cast.Omar).UploadAsync(new AttachmentPlace { FormId = id }, "hero.png");

        await TestWorkspace.AssertRefusedAsync(Refusal.AnswerFileGone, () => SendAsync(id, filling => filling.Answers[2].Files = [new AnswerFile("hero.png", file)]));
        await SendAsync(id, filling => filling.Answers[2].Files = [new AnswerFile("Mood board", Url: "https://example.com/board")]);

        AttachmentView link = Assert.Single((await OnlyTaskAsync()).Attachments!);
        Assert.Equal(("Mood board", "https://example.com/board", null), (link.Name, link.Url, link.AddedBy));
    }

    [Fact]
    public async Task The_page_of_a_form_is_kept_from_search_engines_and_other_sites()
    {
        using HttpClient outside = Cast.Workspace.Server.CreateClient();

        using HttpResponseMessage form = await outside.GetAsync(new Uri(FormLink.PathOf(Guid.NewGuid()), UriKind.Relative), Ct);
        using HttpResponseMessage other = await outside.GetAsync(new Uri("/", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        Assert.Equal(["noindex, nofollow"], form.Headers.GetValues("X-Robots-Tag"));
        Assert.Contains("frame-ancestors 'none'", form.Headers.GetValues("Content-Security-Policy").Single());
        Assert.False(other.Headers.Contains("X-Robots-Tag"));
    }

    /// <summary>Sends <paramref name="written" /> as a long answer and checks that the task it makes holds no link to anything in Hasana.</summary>
    private async Task AssertNoLinksLeftAsync(string written)
    {
        long id = await OpenToAnyoneAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.LongText, "Tell us more")));

        await SendAsync(id, filling => filling.Answers[2].Text = written);

        string stored = (await Cast.Dina.Tasks.GetTaskAsync(await NewestTaskIdAsync(), Ct)).StoredDescription;
        Assert.Contains("Tell us more", stored);
        Assert.DoesNotContain(stored.ParseMarkdown(Ct).Descendants<LinkInline>(), link => MentionLink.TryParseKind(link.Url, out _));
    }

    private async Task AllowAsync(bool isAllowed)
    {
        OrganisationSettingsForm form = (await Settings.GetAsync(Ct)).ToForm();
        form.CanOpenFormsToAnyone = isAllowed;
        await Settings.ChangeAsync(form, Ct);
    }

    /// <summary>Opens a Form as <see cref="FormCast.OpenAsync" /> does, to anyone, allowing that first.</summary>
    private async Task<long> OpenToAnyoneAsync(Action<FormContentForm>? change = null, long? projectId = null)
    {
        await AllowAsync(true);
        long id = await Forms.OpenAsync(change, projectId);
        await Forms.SetAudienceAsync(id, FormAudience.Anyone);
        return id;
    }

    /// <summary>The Public form filled in by Nada, the task named and the rest given by <paramref name="answer" />.</summary>
    private async Task<PublicFormSubmission> FillAsync(Guid key, Action<FormFilling>? answer = null)
    {
        PublicFormFilling filling = new(await Outside.GetPublicFormAsync(key, Ct), DateOnly.MinValue);
        filling.Contact.Take(NADA);
        filling.Answers.AnswerFor(FormAnswerPlace.Name)!.Line = "A banner";
        answer?.Invoke(filling.Answers);
        return filling.ToSubmission();
    }

    /// <summary>A new Public form filled in as <see cref="FillAsync" /> does, with two long answers.</summary>
    private async Task<PublicFormSubmission> FillLongAsync(string first, string second)
    {
        long id = await OpenToAnyoneAsync(content => content.Questions.AddRange([FormCast.Question(FormQuestionKind.LongText, "Tell us more"), FormCast.Question(FormQuestionKind.LongText, "Anything else?")]));
        return await FillAsync(await Forms.KeyAsync(id), filling => (filling.Answers[2].Text, filling.Answers[3].Text) = (first, second));
    }

    private async Task<PublicFormReceipt> SendAsync(long formId, Action<FormFilling>? answer = null) =>
        await Outside.SendPublicFormAsync(await FillAsync(await Forms.KeyAsync(formId), answer), Ct);

    private async Task<TaskDetail> OnlyTaskAsync() => await Cast.Dina.Tasks.GetTaskAsync(Assert.Single(await TaskIdsAsync()), Ct);

    private async Task<long> NewestTaskIdAsync() => (await TaskIdsAsync()).Max();

    private async Task<IReadOnlyList<long>> TaskIdsAsync() =>
        (await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId }, Ct)).Sections.SelectMany(section => section.Tasks).Select(task => task.Id).ToList();
}
