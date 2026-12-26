using System.Net;
using Hasana.Application.Attachments;
using Hasana.Application.Forms;
using Hasana.Application.Settings;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Forms;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Files and links that answer a Form, from their upload to the task they end on.</summary>
[Collection<OrganisationTests>]
public sealed class FormFileTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private const int MEGABYTE = 1024 * 1024;

    [Fact]
    public async Task Files_and_links_become_attachments_of_the_task_even_from_someone_who_may_not_read_the_project()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long form = await Forms.OpenAsync(AskForFiles, hidden);
        long file = await UploadAsync(Cast.Omar, form);

        long task = await Forms.SendAsync((Cast.Omar, form, "A banner"), filling => filling.Answers[2].Files =
            [new AnswerFile("hero.png", file), new AnswerFile("The brief", Url: "https://example.com/brief")]);

        TaskDetail detail = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal([("hero.png", null, "Omar Haddad"), ("The brief", "https://example.com/brief", "Omar Haddad")], detail.Attachments!.Select(item => (item.Name, item.Url, item.AddedBy!.Name)));
        Assert.Equal("", detail.Description);
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Mona).DownloadStatusAsync(file));
    }

    [Fact]
    public async Task An_upload_is_read_by_its_sender_alone_until_it_is_sent_and_can_be_taken_off()
    {
        long form = await Forms.OpenAsync(AskForFiles);
        long file = await UploadAsync(Cast.Omar, form);

        AttachmentRun run = await Files(Cast.Omar).Service.GetRunAsync(file, Ct);
        Assert.Equal((file, null, null, true), (Assert.Single(run.Files).Id, run.TaskId, run.ProjectId, run.IsUnposted));
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Omar).DownloadStatusAsync(file));
        Assert.Equal(HttpStatusCode.NotFound, await Files(Cast.Mona).DownloadStatusAsync(file));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(Cast.Mona).Service.RemoveAsync(file, Ct));
        await Files(Cast.Omar).Service.RemoveAsync(file, Ct);

        Assert.Equal(HttpStatusCode.NotFound, await Files(Cast.Omar).DownloadStatusAsync(file));
        await AssertGoneAsync(form, file);
    }

    [Fact]
    public async Task A_file_of_someone_else_of_another_form_or_sent_before_is_refused_with_its_question()
    {
        long form = await Forms.OpenAsync(AskForFiles);
        long other = await Forms.OpenAsync(AskForFiles);
        long sent = await UploadAsync(Cast.Omar, form);
        await Forms.SendAsync((Cast.Omar, form, "A banner"), filling => filling.Answers[2].Files = [new AnswerFile("hero.png", sent)]);

        await AssertGoneAsync(form, await UploadAsync(Cast.Mona, form));
        await AssertGoneAsync(form, await UploadAsync(Cast.Omar, other));
        await AssertGoneAsync(form, sent);
    }

    [Fact]
    public async Task Only_an_open_form_that_asks_for_files_takes_them_within_the_size_limit()
    {
        long form = await Forms.OpenAsync(AskForFiles);
        long asksNone = await Forms.OpenAsync();
        IOrganisationSettingsService settings = Cast.Workspace.Server.Api<IOrganisationSettingsService>(Cast.Workspace.Admin.Browser);
        OrganisationSettingsForm changed = (await settings.GetAsync(Ct)).ToForm();
        changed.AttachmentSizeLimitMegabytes = 1;
        await settings.ChangeAsync(changed, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.AttachmentTooLarge, () => Files(Cast.Omar).UploadAsync(new AttachmentPlace { FormId = form }, ("big.png", new ByteArrayContent(new byte[MEGABYTE + 1]))));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => UploadAsync(Cast.Omar, asksNone));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => UploadAsync(Cast.Omar, TestWorkspace.UNKNOWN_ID));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(Cast.Mona).UploadAsync(new AttachmentPlace { FormId = form, ProjectId = Cast.ProjectId }, "hero.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () =>
            Files(Cast.Omar).Service.AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { FormId = form }, Url = "https://example.com" }, Ct));
        await Forms.Of(Cast.Dina).SetAudienceAsync(new FormAudienceForm { FormId = form }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => UploadAsync(Cast.Omar, form));
        Assert.Empty(Cast.Workspace.Server.Files.Keys);
    }

    [Fact]
    public async Task Twenty_files_and_links_answer_a_question_and_no_more_and_each_link_is_a_web_address()
    {
        long form = await Forms.OpenAsync(content =>
        {
            AskForFiles(content);
            content.Questions[2].IsRequired = true;
        });

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingAnswer, () => SendAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyAnswerFiles, () => SendAsync(Links(21)));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidLink, () => SendAsync(new AnswerFile("Script", Url: "javascript:alert(1)")));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidLink, () => SendAsync(new AnswerFile("Nothing")));
        long task = await SendAsync(Links(20));

        Assert.Equal(20, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Attachments!.Count);

        Task<long> SendAsync(params AnswerFile[] files) => Forms.SendAsync((Cast.Omar, form, "A banner"), filling => filling.Answers[2].Files = files);

        static AnswerFile[] Links(int count) => Enumerable.Range(1, count).Select(number => new AnswerFile($"Link {number}", Url: $"https://example.com/{number}")).ToArray();
    }

    [Fact]
    public async Task Files_of_a_hidden_question_are_dropped()
    {
        long form = await Forms.OpenAsync(content =>
        {
            FormQuestionForm hasPictures = FormCast.Question(FormQuestionKind.YesNo, "Any pictures?");
            content.Questions.AddRange([hasPictures, FormCast.ShownFor(FormCast.RequiredQuestion(FormQuestionKind.Files, "Which?"), (hasPictures, [0]))]);
        });
        IReadOnlyList<FormQuestionView> questions = (await Forms.ReadAsync(Cast.Omar, form)).Questions;
        long file = await UploadAsync(Cast.Omar, form);
        FormSubmission sent = await Forms.AnswerAsync((Cast.Omar, form, "A banner"), filling => FormCast.Pick(filling.Answers[2], 1));
        sent.Answers.Add(new SubmittedAnswer { QuestionId = questions[3].Id, Files = [new AnswerFile("hero.png", file)] });

        long task = (await Forms.Of(Cast.Omar).SendAsync(sent, Ct)).TaskId;

        Assert.Empty((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Attachments!);
    }

    [Fact]
    public async Task Of_two_sendings_of_one_file_at_once_one_is_refused()
    {
        long form = await Forms.OpenAsync(AskForFiles);
        long file = await UploadAsync(Cast.Omar, form);
        FormSubmission sent = await Forms.AnswerAsync((Cast.Omar, form, "A banner"), filling => filling.Answers[2].Files = [new AnswerFile("hero.png", file)]);
        List<Refusal?> outcomes = new();

        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE", SendAsync, SendAsync);

        Assert.Equal([null, Refusal.AnswerFileGone], outcomes.Order());

        async Task SendAsync()
        {
            Refusal? outcome = await TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Omar).SendAsync(sent, Ct));
            lock (outcomes)
                outcomes.Add(outcome);
        }
    }

    /// <summary>Adds an optional question for files.</summary>
    private static void AskForFiles(FormContentForm content) => content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Any pictures?"));

    private AttachmentCalls Files(TestWorkspace.Member member) => new(Cast.Workspace, member);

    private Task<long> UploadAsync(TestWorkspace.Member member, long formId) => Files(member).UploadAsync(new AttachmentPlace { FormId = formId }, "hero.png");

    /// <summary>Asserts that Omar cannot send the Form with the file.</summary>
    private async Task AssertGoneAsync(long formId, long fileId)
    {
        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() =>
            Forms.SendAsync((Cast.Omar, formId, "A banner"), filling => filling.Answers[2].Files = [new AnswerFile("hero.png", fileId)]));
        Assert.Equal([("Any pictures?", Refusal.AnswerFileGone)], refused.Answers.Select(answer => (answer.Question, answer.Reason)));
    }
}
