using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hasana.Application.Attachments;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Domain.Attachments;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Hasana.Server.Apis.Forms;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Files someone without an account adds to a Public form, on an install with a malware scanner unless a test says otherwise.</summary>
[Collection<OrganisationTests>]
public sealed class PublicFormFileTests(PostgresContainer postgres) : PublicFormTestsBase(postgres)
{
    private const int MEGABYTE = 1024 * 1024;

    private readonly FakeClamAv _clamAv = new();

    private HasanaSession Server => Cast.Workspace.Server;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _clamAv.Dispose();
    }

    [Fact]
    public async Task A_file_ends_on_the_task_added_by_Outside_and_is_given_out_once_scanned()
    {
        _clamAv.IsDown = true;
        long id = await OpenToAnyoneAsync(AskForFiles);
        long task = (await SendWithAsync(id, await AddAsync(id, "hero.png"), new AnswerFile("The brief", Url: "https://example.com/brief"))).Single();

        IReadOnlyList<AttachmentView> files = await FilesOfAsync(task);
        Assert.Equal([("hero.png", null, ScanState.Scanning), ("The brief", "https://example.com/brief", ScanState.Ready)], files.Select(file => (file.Name, file.Url, file.Scan)));
        Assert.All(files, file => Assert.Null(file.AddedBy));
        AttachmentCalls mona = new(Cast.Workspace, Cast.Mona);
        Assert.Equal(HttpStatusCode.NotFound, await mona.DownloadStatusAsync(files[0].Id));

        _clamAv.IsDown = false;
        await UntilAsync(async () => (await FilesOfAsync(task))[0].Scan == ScanState.Ready);
        Assert.Equal(HttpStatusCode.OK, await mona.DownloadStatusAsync(files[0].Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_infected_file_shows_as_blocked_and_nobody_is_told(bool isScannedBeforeSending)
    {
        long id = await OpenToAnyoneAsync(AskForFiles);
        _clamAv.IsDown = !isScannedBeforeSending;
        AnswerFile virus = await AddAsync(id, ("virus.png", Bytes(FakeClamAv.INFECTED)));
        if (isScannedBeforeSending)
            await UntilNothingIsStoredAsync();

        long task = (await SendWithAsync(id, virus)).Single();
        _clamAv.IsDown = false;
        await UntilNothingIsStoredAsync();

        AttachmentView file = Assert.Single(await FilesOfAsync(task));
        Assert.Equal(ScanState.Infected, file.Scan);
        Assert.Equal(HttpStatusCode.NotFound, await new AttachmentCalls(Cast.Workspace, Cast.Mona).DownloadStatusAsync(file.Id));
        foreach (TestWorkspace.Member member in new[] { Cast.Workspace.Admin, Cast.Sami, Cast.Dina, Cast.Mona })
            Assert.Equal(0, await Cast.Workspace.ToldAsync(member, NoticeKind.FileInfected));
    }

    [Fact]
    public async Task Without_a_scanner_the_form_takes_only_links_and_a_link_answers_a_required_question()
    {
        await Cast.DisposeAsync();
        Use(await ArtTeamCast.StartAsync(Postgres));
        long id = await OpenToAnyoneAsync(content =>
        {
            AskForFiles(content);
            content.Questions[2].IsRequired = true;
        });

        Assert.Null((await Outside.GetPublicFormAsync(await Forms.KeyAsync(id), Ct)).FileSizeLimit);
        Assert.False((await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).CanTakeOutsideFiles);
        await TestWorkspace.AssertRefusedAsync(Refusal.OutsideFilesNotTaken, () => AddAsync(id, "hero.png"));
        Assert.Empty(Server.Files.Keys);
        await TestWorkspace.AssertRefusedAsync(Refusal.OutsideFilesNotTaken, () => SendWithAsync(id, new AnswerFile("hero.png", Seal: "made up")));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingAnswer, () => SendWithAsync(id));

        Assert.Single(await SendWithAsync(id, new AnswerFile("The brief", Url: "https://example.com/brief")));
    }

    [Fact]
    public async Task A_file_over_25_MB_or_over_a_lower_Attachment_size_limit_is_refused()
    {
        long id = await OpenToAnyoneAsync(AskForFiles);
        Guid key = await Forms.KeyAsync(id);
        Assert.True((await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).CanTakeOutsideFiles);
        Assert.Equal(25 * MEGABYTE, (await Outside.GetPublicFormAsync(key, Ct)).FileSizeLimit);
        await AddAsync(id, ("whole.png", new ByteArrayContent(new byte[25 * MEGABYTE])));
        await TestWorkspace.AssertRefusedAsync(Refusal.AttachmentTooLarge, () => AddAsync(id, ("big.png", new ByteArrayContent(new byte[(25 * MEGABYTE) + 1]))));

        OrganisationSettingsForm lower = (await Settings.GetAsync(Ct)).ToForm();
        lower.AttachmentSizeLimitMegabytes = 1;
        await Settings.ChangeAsync(lower, Ct);

        Assert.Equal(MEGABYTE, (await Outside.GetPublicFormAsync(key, Ct)).FileSizeLimit);
        await TestWorkspace.AssertRefusedAsync(Refusal.AttachmentTooLarge, () => AddAsync(id, ("big.png", new ByteArrayContent(new byte[MEGABYTE + 1]))));
    }

    [Fact]
    public async Task An_11th_file_over_all_questions_is_refused_and_links_do_not_count()
    {
        long id = await OpenToAnyoneAsync(content =>
        {
            AskForFiles(content);
            AskForFiles(content);
        });
        List<AnswerFile> files = [];
        for (int index = 0; index <= OutsideSending.MAX_FILES; index++)
            files.Add(await AddAsync(id, $"{index}.png"));

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => SendAsync(id, filling => (filling.Answers[2].Files, filling.Answers[3].Files) = (files[..6], files[6..])));
        AnswerRefusal answer = Assert.Single(refused.Answers);
        Assert.Equal((Refusal.TooManyOutsideFiles, "Any pictures?"), (answer.Reason, answer.Question));
        Assert.Empty(await TaskIdsAsync());

        await SendAsync(id, filling => (filling.Answers[2].Files, filling.Answers[3].Files) = ([.. files[..6], new AnswerFile("The brief", Url: "https://example.com/brief")], files[6..10]));
        Assert.Equal(11, (await FilesOfAsync((await TaskIdsAsync()).Single())).Count);
    }

    [Fact]
    public async Task An_11th_file_uploaded_beside_the_others_is_refused_as_the_form_is_sent()
    {
        long id = await OpenToAnyoneAsync(AskForFiles);
        AnswerFile[] files = await Task.WhenAll(Enumerable.Range(0, OutsideSending.MAX_FILES + 1).Select(index => AddAsync(id, $"{index}.png")));

        AnswersRefusedException refused = await Assert.ThrowsAsync<AnswersRefusedException>(() => SendWithAsync(id, files));

        Assert.Equal(Refusal.TooManyOutsideFiles, Assert.Single(refused.Answers).Reason);
        Assert.Empty(await TaskIdsAsync());
        await SendWithAsync(id, files[1..]);
        Assert.Equal(OutsideSending.MAX_FILES, (await FilesOfAsync((await TaskIdsAsync()).Single())).Count);
    }

    [Fact]
    public async Task A_file_made_up_of_another_form_of_someone_signed_in_or_sent_before_is_refused()
    {
        long id = await OpenToAnyoneAsync(AskForFiles);
        AnswerFile sent = await AddAsync(id, "hero.png");
        await SendWithAsync(id, sent);
        AnswerFile elsewhere = await AddAsync(await OpenToAnyoneAsync(AskForFiles), "hero.png");
        long omars = await new AttachmentCalls(Cast.Workspace, Cast.Omar).UploadAsync(new AttachmentPlace { FormId = id }, "hero.png");
        long draft;
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            await AddAsync(id, "draft.png");
            draft = await db.Attachments.Where(file => file.Name == "draft.png").Select(file => file.Id).SingleAsync(Ct);
        }

        foreach (AnswerFile wrong in new[] { sent, elsewhere, new AnswerFile("hero.png", Seal: "made up"), new AnswerFile("hero.png", omars), new AnswerFile("draft.png", draft) })
            await TestWorkspace.AssertRefusedAsync(Refusal.AnswerFileGone, () => SendWithAsync(id, wrong));

        Assert.Single(await TaskIdsAsync());
    }

    [Fact]
    public async Task Files_are_taken_only_for_a_public_form_that_is_open_and_asks_for_them()
    {
        long asksNone = await OpenToAnyoneAsync();
        long closed = await OpenToAnyoneAsync(AskForFiles);
        await Forms.SetAudienceAsync(closed, FormAudience.Organisation);

        await TestWorkspace.AssertRefusedAsync(Refusal.FormChanged, () => AddAsync(asksNone, "hero.png"));
        Assert.NotNull(await TestWorkspace.OutcomeAsync(() => AddAsync(closed, "hero.png")));
        using HttpResponseMessage keyless = await PostAsync(PublicFormRoutes.UPLOAD, new ByteArrayContent([1]));

        Assert.Equal(HttpStatusCode.BadRequest, keyless.StatusCode);
        Assert.Empty(Server.Files.Keys);
    }

    [Fact]
    public async Task An_uploaded_file_cannot_be_read_back_by_anyone()
    {
        long id = await OpenToAnyoneAsync(AskForFiles);
        const string text = "Only the team reads this";
        AnswerFile file = await AddAsync(id, ("hero.txt", Bytes(text)));
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        long attachment = await db.Attachments.Select(added => added.Id).SingleAsync(Ct);
        await UntilAsync(async () => await db.Attachments.AnyAsync(added => added.Scan == ScanState.Ready, Ct));

        foreach (TestWorkspace.Member member in new[] { Cast.Workspace.Admin, Cast.Dina, Cast.Omar })
        {
            AttachmentCalls calls = new(Cast.Workspace, member);
            Assert.Equal(HttpStatusCode.NotFound, await calls.DownloadStatusAsync(attachment));
            Assert.NotNull(await TestWorkspace.OutcomeAsync(() => calls.Service.GetRunAsync(attachment, Ct)));
        }

        using HttpResponseMessage byId = await Server.CreateClient().GetAsync(AttachmentRoutes.ContentPathOf(attachment), Ct);
        using HttpResponseMessage bySeal = await Server.CreateClient().GetAsync($"{PublicFormRoutes.UPLOAD}?{PublicFormRoutes.KEY_PARAMETER}={file.Seal}", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, byId.StatusCode);
        Assert.DoesNotContain(text, await bySeal.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Files_of_a_form_never_sent_are_gone_after_a_day()
    {
        long id = await OpenToAnyoneAsync(AskForFiles);
        AnswerFile left = await AddAsync(id, "left.png");
        long task = (await SendWithAsync(id, await AddAsync(id, "sent.png"))).Single();
        await UntilAsync(async () => (await FilesOfAsync(task))[0].Scan == ScanState.Ready);
        Assert.Equal(2, Server.Files.Keys.Count);

        Server.Clock.Advance(TimeSpan.FromDays(1));
        await Cast.Workspace.RunJobsUntilFilesKeptAsync(1);

        Assert.Equal("sent.png", Assert.Single(await FilesOfAsync(task)).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.AnswerFileGone, () => SendWithAsync(id, left));
    }

    [Fact]
    public async Task One_connection_adds_no_more_files_an_hour_than_all_its_requests_take()
    {
        long id = await OpenToAnyoneAsync(AskForFiles);
        Server.VisitorAddress = IPAddress.Parse("198.51.100.7");
        using (HttpResponseMessage first = await PostAsync(PublicFormRoutes.UploadPathOf(await Forms.KeyAsync(id)), new ByteArrayContent([])))
            Assert.True(first.IsSuccessStatusCode);

        for (int index = 1; index < HttpVisitorConnection.MAX_UPLOADS; index++)
            await TestWorkspace.OutcomeAsync(() => AddToAsync(Guid.NewGuid(), ("hero.png", Bytes("clean"))));

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFromConnection, () => AddAsync(id, "hero.png"));
        Server.VisitorAddress = IPAddress.Parse("198.51.100.8");
        await AddAsync(id, "hero.png");
    }

    private protected override Task<ArtTeamCast> StartCastAsync() => ArtTeamCast.StartAsync(Postgres, builder => builder.UseSetting(FakeClamAv.SETTING, _clamAv.Address));

    private static void AskForFiles(FormContentForm content) => content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Any pictures?"));

    /// <summary>Sends the Form with <paramref name="files" /> as the answer to its question for them, and answers the ids of the project's tasks.</summary>
    private async Task<IReadOnlyList<long>> SendWithAsync(long formId, params AnswerFile[] files)
    {
        await SendAsync(formId, filling => filling.Answers[2].Files = files);
        return await TaskIdsAsync();
    }

    private static ByteArrayContent Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    private Task<AnswerFile> AddAsync(long formId, string name) => AddAsync(formId, (name, Bytes("clean")));

    private async Task<AnswerFile> AddAsync(long formId, (string Name, HttpContent Content) file) => await AddToAsync(await Forms.KeyAsync(formId), file);

    /// <summary>Adds a file as the browser of someone without an account does, throwing the refusal the answer carries.</summary>
    private async Task<AnswerFile> AddToAsync(Guid key, (string Name, HttpContent Content) file)
    {
        using HttpResponseMessage response = await PostAsync($"{PublicFormRoutes.UploadPathOf(key)}&{AttachmentRoutes.NAME_PARAMETER}={file.Name}", file.Content);
        RemoteEnvelope envelope = (await response.Content.ReadFromJsonAsync<RemoteEnvelope>(RemoteJson.OPTIONS, Ct))!;
        return envelope.Status == RemoteStatus.Ok
            ? new AnswerFile(file.Name, Seal: envelope.Result!.Value.GetString())
            : throw new RefusedException(envelope.Error!.Data.Deserialize<Refusal>(RemoteJson.OPTIONS));
    }

    private Task<HttpResponseMessage> PostAsync(string address, HttpContent content)
    {
        content.Headers.ContentType = new MediaTypeHeaderValue(AttachmentRoutes.UPLOAD_CONTENT_TYPE);
        return Server.CreateClient().PostAsync(address, content, Ct);
    }

    private async Task<IReadOnlyList<AttachmentView>> FilesOfAsync(long taskId) => (await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Attachments!;

    private Task UntilNothingIsStoredAsync() => UntilAsync(() => Task.FromResult(Server.Files.Keys.Count == 0));

    private async Task UntilAsync(Func<Task<bool>> isReached)
    {
        for (int attempt = 0; attempt < 400 && !await isReached(); attempt++)
        {
            Server.Clock.Advance(TimeSpan.FromSeconds(30));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.True(await isReached(), "The scan did not get there.");
    }
}
