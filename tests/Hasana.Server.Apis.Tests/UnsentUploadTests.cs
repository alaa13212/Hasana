using System.Text;
using System.Text.RegularExpressions;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Drafts;
using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>How many files one person may have uploaded and not sent, and how large they may be together.</summary>
public sealed class UnsentUploadTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private const int MEGABYTE = 1024 * 1024;

    private long _task;

    private HasanaSession Server => Cast.Workspace.Server;

    private AttachmentCalls Files => new(Cast.Workspace, Cast.Mona);

    private AttachmentPlace ForComment => new() { TaskId = _task, IsForComment = true };

    [Fact]
    public async Task The_101st_unsent_file_is_refused_until_one_is_sent_or_removed()
    {
        await PrepareAsync();
        await SeedUnsentAsync(98);
        await UploadAsync(new AttachmentPlace { TaskId = _task });
        long sent = await UploadAsync(ForComment);
        long removed = await UploadAsync(ForComment);
        int kept = Server.Files.Keys.Count;

        await AssertFullAsync(ForComment);
        await AssertFullAsync(new AttachmentPlace { FormId = await Forms.OpenAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Any pictures?"))) });

        Assert.Equal(kept, Server.Files.Keys.Count);
        await UploadAsync(new AttachmentPlace { TaskId = _task });
        await new AttachmentCalls(Cast.Workspace, Cast.Sami).UploadAsync(ForComment, "sami.png");
        await Server.Api<ICommentService>(Cast.Mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = _task, AttachmentIds = [sent] }, Ct);
        await UploadAsync(ForComment);
        await AssertFullAsync(ForComment);
        await Files.Service.RemoveAsync(removed, Ct);
        await UploadAsync(ForComment);
        await AssertFullAsync(ForComment);
    }

    [Fact]
    public async Task Unsent_files_come_to_20_times_the_size_limit_at_most_and_one_of_untold_length_counts_as_the_largest()
    {
        await PrepareAsync();
        await LimitToOneMegabyteAsync();
        await SeedUnsentAsync(19, MEGABYTE);
        await SeedUnsentAsync(1);

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyUnsentFiles, () => Files.UploadAsync(ForComment, ("untold.png", new StreamContent(new UnmeasuredStream([1, 2, 3])))));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyUnsentFiles, () => Files.UploadAsync(ForComment, ("large.png", new ByteArrayContent(new byte[MEGABYTE]))));
        Assert.Empty(Server.Files.Keys);
        await Files.UploadAsync(ForComment, ("fits.png", new ByteArrayContent(new byte[MEGABYTE - 1])));

        await AssertFullAsync(ForComment);
    }

    [Fact]
    public async Task Of_uploads_sent_at_once_only_as_many_as_there_is_room_for_are_taken()
    {
        await PrepareAsync();
        await SeedUnsentAsync(96);

        Refusal?[] outcomes = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => TestWorkspace.OutcomeAsync(() => UploadAsync(ForComment))));

        Assert.Equal(4, outcomes.Count(outcome => outcome is null));
        Assert.Equal(8, outcomes.Count(outcome => outcome == Refusal.TooManyUnsentFiles));
        Assert.Equal(4, Server.Files.Keys.Count);
    }

    [Fact]
    public async Task A_file_still_being_received_counts_and_holds_up_no_other_upload()
    {
        await PrepareAsync();
        await SeedUnsentAsync(98);
        HeldStream held = new();
        Task<long> slow = Files.UploadAsync(ForComment, ("slow.png", new StreamContent(held)));
        await UntilReceivingAsync(1);

        await UploadAsync(ForComment);
        await AssertFullAsync(ForComment);
        Assert.False(slow.IsCompleted);

        held.LetGo();
        await slow;
        await UntilReceivingAsync(0);
        await AssertFullAsync(ForComment);
    }

    [Fact]
    public async Task A_failed_upload_does_not_count()
    {
        await PrepareAsync();
        await SeedUnsentAsync(99);
        Server.Files.SavesLeft = 0;
        await Assert.ThrowsAnyAsync<Exception>(() => UploadAsync(ForComment));
        Server.Files.SavesLeft = null;

        await UploadAsync(ForComment);

        await AssertFullAsync(ForComment);
    }

    [Fact]
    public async Task An_upload_cut_off_before_it_could_be_uncounted_counts_for_a_day()
    {
        await Cast.DisposeAsync();
        Use(await ArtTeamCast.StartWithWorkersAsync(Postgres));
        await PrepareAsync();
        await SeedUnsentAsync(99);
        Server.Files.SavesLeft = 0;
        using (FailingWrites.Of(Server, "DELETE FROM uploads_in_progress "))
            await Assert.ThrowsAnyAsync<Exception>(() => UploadAsync(ForComment));

        Server.Files.SavesLeft = null;
        await AssertFullAsync(ForComment);

        Server.Clock.Advance(TimeSpan.FromDays(1));
        await UntilReceivingAsync(0);

        await UploadAsync(ForComment);
    }

    [Fact]
    public async Task Files_in_a_saved_draft_count_after_a_day_but_not_once_their_task_is_out_of_reach()
    {
        await Cast.DisposeAsync();
        Use(await ArtTeamCast.StartWithWorkersAsync(Postgres));
        await PrepareAsync();
        long kept = await UploadAsync(ForComment);
        await Server.Api<IDraftService>(Cast.Mona.Browser).SaveDraftAsync(new SaveDraftForm { Place = DraftPlace.OfComment(_task), Text = "Look", AttachmentIds = [kept] }, Ct);
        long deleted = _task;
        await PrepareAsync();
        Server.Clock.Advance(TimeSpan.FromDays(1));
        await SeedUnsentAsync(99);

        await AssertFullAsync(ForComment);

        await Server.Api<IDeletionService>(Cast.Mona.Browser).DeleteTaskAsync(deleted, Ct);
        await UploadAsync(ForComment);
        await AssertFullAsync(ForComment);
    }

    [Fact]
    public async Task A_picture_no_text_shows_yet_counts_for_a_day()
    {
        await PrepareAsync();
        long goal = await MakeGoalAsync();
        await SeedUnsentAsync(99);
        await UploadAsync(new AttachmentPlace { GoalId = goal });

        await AssertFullAsync(new AttachmentPlace { GoalId = goal });

        Server.Clock.Advance(TimeSpan.FromDays(1));
        await UploadAsync(new AttachmentPlace { GoalId = goal });
    }

    [Fact]
    public async Task A_picture_only_a_draft_shows_counts_after_a_day_until_the_draft_lets_go_or_is_out_of_reach()
    {
        await PrepareAsync();
        AttachmentPlace inGoal = new() { GoalId = await MakeGoalAsync() };
        await SeedUnsentAsync(99);
        await KeepInDraftAsync(Cast.Mona, await UploadAsync(inGoal));
        await PassDayAsync();
        await PassDayAsync();

        await AssertFullAsync(inGoal);

        await Server.Api<IDraftService>(Cast.Mona.Browser).DiscardDraftAsync(DraftPlace.OfComment(_task), Ct);
        await KeepInDraftAsync(Cast.Mona, await UploadAsync(inGoal));
        await PassDayAsync();
        await AssertFullAsync(inGoal);

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        long elsewhere = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Elsewhere");
        await db.Attachments.Where(file => file.IsDraft).ExecuteUpdateAsync(setters => setters.SetProperty(file => file.TaskId, elsewhere), Ct);
        await Server.Api<IDeletionService>(Cast.Mona.Browser).DeleteTaskAsync(_task, Ct);
        await UploadAsync(inGoal);
        await AssertFullAsync(inGoal);
    }

    [Fact]
    public async Task A_picture_only_someone_elses_draft_shows_counts_for_a_day()
    {
        await PrepareAsync();
        AttachmentPlace inGoal = new() { GoalId = await MakeGoalAsync() };
        await SeedUnsentAsync(99);
        long picture = await UploadAsync(inGoal);
        await KeepInDraftAsync(Cast.Sami, picture);
        await AssertFullAsync(inGoal);

        await PassDayAsync();

        await UploadAsync(inGoal);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.True(await db.Attachments.AnyAsync(file => file.Id == picture, Ct));
    }

    [Fact]
    public async Task An_agents_files_count_together_and_the_agent_is_told_the_limit()
    {
        await PrepareAsync();
        await SeedUnsentAsync(100);
        await SeedReceivingAsync(98);
        await using McpClient agent = await Server.Agents.OpenMcpAsync((await Server.Agents.ConnectAsync(Cast.Mona.Browser)).AccessToken);

        CallToolResult refused = await agent.CallToolAsync("add_attachments", McpClientCalls.Args(new { attachments = new { taskId = _task, files = FilesOf(3) } }), cancellationToken: Ct);

        Assert.True(refused.IsError);
        string told = Assert.IsType<TextContentBlock>(Assert.Single(refused.Content)).Text;
        Assert.StartsWith("Refused: TooManyUnsentFiles. You can have at most 100 files", told);
        Assert.EndsWith("Nothing was changed. From agents only the files being uploaded now count, those of this call included, so fewer at once can go through.", told);
        Assert.Single(Regex.Matches(told, "at most 100 files"));
        Assert.Single(Regex.Matches(told, "20 times the size limit"));
        Assert.Empty(Server.Files.Keys);
        await agent.CallOkAsync("add_attachments", new { attachments = new { taskId = _task, files = FilesOf(2) } });
        await agent.CallOkAsync("add_comment", new { comment = new { taskId = _task, body = "See", files = FilesOf(2) } });
    }

    [Fact]
    public async Task A_wizard_round_is_finished_beside_100_unsent_files_and_one_closed_meanwhile_leaves_no_file()
    {
        await PrepareAsync();
        long round = await Files.UploadAsync(new AttachmentPlace { TaskId = _task }, ("checkout.json", new ByteArrayContent(Encoding.UTF8.GetBytes(WizardFiles.ROUND))));
        await SeedUnsentAsync(100);
        IWizardRoundService rounds = Server.Api<IWizardRoundService>(Cast.Mona.Browser);
        await rounds.AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = 4 }), Ct);
        await rounds.FinishAsync(round, Ct);
        Assert.Equal(2, Server.Files.Keys.Count);
        await rounds.AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = 7 }), Ct);
        await rounds.CloseAsync(round, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.WizardRoundClosed, () => rounds.FinishAsync(round, Ct));

        Assert.Equal(2, Server.Files.Keys.Count);
    }

    private static object[] FilesOf(int count) => Enumerable.Range(0, count).Select(object (index) => new { name = $"{index}.txt", contentBase64 = Convert.ToBase64String("clean"u8) }).ToArray();

    private async Task PrepareAsync() => _task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch the hero");

    private Task<long> MakeGoalAsync() => Server.Api<IGoalService>(Cast.Sami.Browser).CreateGoalAsync(
        new NewGoalForm { Name = "Ship", TeamId = Cast.ArtId, Visibility = ItemVisibility.Private, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1) }, Ct);

    /// <summary>Has <paramref name="author" /> save a draft of a comment on the task that shows <paramref name="picture" />.</summary>
    private Task KeepInDraftAsync(TestWorkspace.Member author, long picture) =>
        Server.Api<IDraftService>(author.Browser).SaveDraftAsync(new SaveDraftForm { Place = DraftPlace.OfComment(_task), Text = $"![hero.png](hasana:attachment/{picture})" }, Ct);

    /// <summary>Lets a day go by and runs the clean-up of Text pictures.</summary>
    private Task PassDayAsync()
    {
        Server.Clock.Advance(TimeSpan.FromDays(1));
        return Server.RunCheckAsync<LeftTextPictureWorker>();
    }

    private Task<long> UploadAsync(AttachmentPlace place) => Files.UploadAsync(place, "hero.png");

    private Task AssertFullAsync(AttachmentPlace place) => TestWorkspace.AssertRefusedAsync(Refusal.TooManyUnsentFiles, () => UploadAsync(place));

    /// <summary>Gives Mona <paramref name="count" /> uploads for comments not posted, straight in the database.</summary>
    private async Task SeedUnsentAsync(int count, long size = 1)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        db.Attachments.AddRange(Enumerable.Range(0, count).Select(index => new Attachment
        {
            TaskId = _task,
            Name = $"{index}.png",
            StorageKey = Guid.NewGuid().ToString("N"),
            Size = size,
            IsDraft = true,
            AddedById = Cast.Mona.Id,
            AddedAt = Server.Clock.GetUtcNow(),
        }));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Has Mona send <paramref name="count" /> files that are still being received, straight in the database.</summary>
    private async Task SeedReceivingAsync(int count)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        db.UploadsInProgress.AddRange(Enumerable.Range(0, count).Select(_ => new UploadInProgress { StorageKey = Guid.NewGuid().ToString("N"), PersonId = Cast.Mona.Id, Size = 1 }));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Waits until <paramref name="count" /> files are being received.</summary>
    private async Task UntilReceivingAsync(int count)
    {
        for (int attempt = 0; attempt < 400 && await CountReceivingAsync() != count; attempt++)
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);

        Assert.Equal(count, await CountReceivingAsync());
    }

    private async Task<int> CountReceivingAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.UploadsInProgress.CountAsync(upload => upload.PersonId == Cast.Mona.Id, Ct);
    }

    private async Task LimitToOneMegabyteAsync()
    {
        IOrganisationSettingsService settings = Server.Api<IOrganisationSettingsService>(Cast.Workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.AttachmentSizeLimitMegabytes = 1;
        await settings.ChangeAsync(form, Ct);
    }
}
