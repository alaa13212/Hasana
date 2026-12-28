using Hasana.Application.Settings;
using System.Net;
using System.Text.Json;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.LiveUpdates;
using Hasana.Application.PrivateNotes;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Deletion;
using Hasana.Domain.Drafts;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The pictures that belong to the texts of goals, Forms and templates themselves.</summary>
public sealed class TextPictureTests(PostgresContainer postgres) : PublicFormTestsBase(postgres)
{
    private static readonly GoalPeriod PERIOD = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);

    private TaskTemplateCast Templates => new(Cast);

    private IProjectTemplateService ProjectTemplates => Of<IProjectTemplateService>(Cast.Mona);

    private IDeletionService Deletions => Of<IDeletionService>(Cast.Workspace.Admin);

    [Fact]
    public async Task A_picture_in_a_goals_description_opens_for_whoever_may_read_the_goal_and_nobody_else()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Private);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        await DescribeGoalAsync(goal, Showing(picture));

        GoalDetail seen = await Of<IGoalService>(Cast.Sami).GetGoalAsync(goal, Ct);
        Assert.Contains($"<img src=\"{AttachmentRoutes.ContentPathOf(picture)}\"", seen.DescriptionHtml, StringComparison.Ordinal);
        Assert.Equal([picture], (await Files(Cast.Sami).Service.GetRunAsync(picture, Ct)).Files.Select(file => file.Id));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (await Files(Cast.Sami).DownloadStatusAsync(picture), await Files(Cast.Omar).DownloadStatusAsync(picture)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(Cast.Omar).Service.GetRunAsync(picture, Ct));

        await Of<IGoalService>(Cast.Mona).AddMemberAsync(new GoalMemberForm { GoalId = goal, PersonId = Cast.Omar.Id }, Ct);
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Omar).DownloadStatusAsync(picture));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => UploadAsync(Cast.Omar, new AttachmentPlace { GoalId = goal }));
    }

    [Fact]
    public async Task Each_text_takes_pictures_only_within_the_size_limit_and_from_whoever_may_change_it()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long form = await Forms.OpenAsync();
        long taskTemplate = await Templates.CreateAsync("Launch");
        long projectTemplate = await CreateProjectTemplateAsync(ItemVisibility.Public);
        foreach ((AttachmentPlace place, Refusal notAllowed) in new[]
                 {
                     (new AttachmentPlace { GoalId = goal }, Refusal.GoalChangeNotAllowed),
                     (new AttachmentPlace { FormId = form, IsInText = true }, Refusal.FormChangeNotAllowed),
                     (new AttachmentPlace { TaskTemplateId = taskTemplate, IsInText = true }, Refusal.ProjectChangeNotAllowed),
                     (new AttachmentPlace { ProjectTemplateId = projectTemplate }, Refusal.ProjectTemplateChangeNotAllowed),
                 })
        {
            foreach (string name in new[] { "call.mp3", "brief.pdf", "notes.txt", "clip.mp4" })
                await TestWorkspace.AssertRefusedAsync(Refusal.TextTakesPicturesOnly, () => Files(Cast.Sami).UploadAsync(place, name));

            await TestWorkspace.AssertRefusedAsync(notAllowed, () => UploadAsync(Cast.Omar, place));
            Assert.True(await UploadAsync(Cast.Sami, place) > 0);
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(Cast.Sami).Service.AddLinkAsync(new NewLinkForm { Place = place, Url = "https://example.com/a.png" }, Ct));
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => UploadAsync(Cast.Sami, new AttachmentPlace { GoalId = goal, FormId = form }));
        await LimitToOneMegabyteAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.AttachmentTooLarge, () => Files(Cast.Sami).UploadAsync(new AttachmentPlace { GoalId = goal }, ("hero.png", new ByteArrayContent(new byte[(1024 * 1024) + 1]))));
    }

    [Theory]
    [InlineData(ScanState.Scanning)]
    [InlineData(ScanState.Infected)]
    public async Task A_blocked_picture_shows_its_name_and_state_and_does_not_open(ScanState scan)
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        await DescribeGoalAsync(goal, Showing(picture));
        await SetScanAsync(picture, scan);

        string html = (await Of<IGoalService>(Cast.Omar).GetGoalAsync(goal, Ct)).DescriptionHtml;
        Assert.Contains(BlockedFileMarkup.OpeningTagOf(scan, isImage: true) + "hero.png", html, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, await Files(Cast.Omar).DownloadStatusAsync(picture));
    }

    [Fact]
    public async Task A_picture_taken_out_is_back_when_the_text_shows_it_again_and_gone_for_good_after_30_days()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long kept = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        long taken = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        long unused = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        await DescribeGoalAsync(goal, Showing(kept, taken));
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await DescribeGoalAsync(goal, Showing(kept));
        Assert.Equal([kept], (await Files(Cast.Omar).Service.GetRunAsync(kept, Ct)).Files.Select(file => file.Id));

        await PassAsync(DeletionRetention.DAYS - 1);
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Mona).DownloadStatusAsync(taken));
        await DescribeGoalAsync(goal, Showing(kept, taken));
        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([kept, taken], await StoredAsync());

        await DescribeGoalAsync(goal, Showing(kept));
        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([kept], await StoredAsync());
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (await Files(Cast.Mona).DownloadStatusAsync(taken), await Files(Cast.Mona).DownloadStatusAsync(unused)));
    }

    [Fact]
    public async Task A_picture_no_text_ever_showed_is_removed_with_its_file_a_day_after_it_was_uploaded()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });

        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromMinutes(1));
        await PassAsync(0);
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Mona).DownloadStatusAsync(picture));

        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await PassAsync(0);
        Assert.Empty(await StoredAsync());
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        DateTimeOffset now = Cast.Workspace.Server.Clock.GetUtcNow();
        Assert.True(await db.Jobs.AnyAsync(job => job.Type.Contains(nameof(ReleaseAttachmentContent)) && job.RunAt == now, Ct));
    }

    [Fact]
    public async Task A_picture_only_a_saved_draft_holds_stays_while_it_does_and_goes_with_it()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        DraftPlace place = DraftPlace.OfComment(await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch"));
        IDraftService drafts = Of<IDraftService>(Cast.Mona);
        await drafts.SaveDraftAsync(new SaveDraftForm { Place = place, Text = Showing(picture) }, Ct);

        await PassAsync(1);
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Mona).DownloadStatusAsync(picture));
        await PassAsync(DeletionRetention.DAYS - 1);
        Assert.Equal([picture], await StoredAsync());

        await drafts.DiscardDraftAsync(place, Ct);
        await PassAsync(0);
        Assert.Equal([picture], await StoredAsync());
        await PassAsync(1);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task A_picture_that_only_a_task_or_a_comment_showed_for_a_moment_keeps_its_30_days()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long described = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        long commented = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.DescribeAsync(task, Showing(described));
        await Cast.Mona.DescribeAsync(task, "Cut");
        ICommentService comments = Of<ICommentService>(Cast.Mona);
        long comment = await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = Showing(commented) }, Ct);
        await comments.EditCommentAsync(new EditCommentForm { CommentId = comment, Body = "Cut" }, Ct);

        await PassAsync(1);
        Assert.Equal([described, commented], await StoredAsync());
        await PassAsync(DeletionRetention.DAYS - 2);
        await Cast.Mona.DescribeAsync(task, Showing(described));
        await PassAsync(1);
        Assert.Equal([described], await StoredAsync());
    }

    [Fact]
    public async Task A_picture_taken_out_of_a_text_and_kept_in_a_draft_stays_30_days_after_the_draft_is_gone()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        await DescribeGoalAsync(goal, Showing(picture));
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await DescribeGoalAsync(goal, "Cut");
        DraftPlace place = DraftPlace.OfComment(await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch"));
        IDraftService drafts = Of<IDraftService>(Cast.Mona);
        await drafts.SaveDraftAsync(new SaveDraftForm { Place = place, Text = Showing(picture) }, Ct);

        await PassAsync(DeletionRetention.DAYS);
        await drafts.DiscardDraftAsync(place, Ct);
        await PassAsync(DeletionRetention.DAYS - 1);
        Assert.Equal([picture], await StoredAsync());
        await PassAsync(1);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task A_picture_first_shown_as_the_copy_of_another_goal_keeps_its_30_days()
    {
        long from = await MakeGoalAsync(ItemVisibility.Public);
        long to = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = from });
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await DescribeGoalAsync(to, Showing(picture));
        long pasted = await ShownInGoalAsync(to);
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await DescribeGoalAsync(to, "Cut");

        await PassAsync(DeletionRetention.DAYS - 1);
        Assert.Equal([picture, pasted], await StoredAsync());
        await PassAsync(1);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task A_text_saved_while_the_clean_up_waits_for_its_picture_keeps_it()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(1));

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await using IDbContextTransaction hold = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM attachments WHERE id = {picture} FOR UPDATE", Ct);
        Task cleanUp = Cast.Workspace.Server.RunCheckAsync<LeftTextPictureWorker>();
        await Cast.Workspace.Server.WaitForBlockedAsync(1).WaitAsync(TimeSpan.FromMinutes(1), Ct);
        await Cast.Mona.DescribeAsync(task, Showing(picture));
        await hold.CommitAsync(Ct);
        await cleanUp;

        Assert.Equal([picture], await StoredAsync());
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Mona).DownloadStatusAsync(picture));
    }

    [Fact]
    public async Task Taking_out_and_putting_back_at_the_same_time_as_the_clean_up_loses_no_picture_a_text_shows()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(1));

        await Task.WhenAll(DescribeGoalAsync(goal, Showing(picture)), Cast.Workspace.Server.RunCheckAsync<LeftTextPictureWorker>());

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        List<Attachment> rows = await db.Attachments.IgnoreQueryFilters().ToListAsync(Ct);
        HttpStatusCode status = await Files(Cast.Omar).DownloadStatusAsync(picture);
        if (rows.Count == 0)
        {
            Assert.Equal(HttpStatusCode.NotFound, status);
            return;
        }

        Attachment kept = Assert.Single(rows);
        Assert.Equal((picture, null, HttpStatusCode.OK), (kept.Id, kept.LeftTextAt, status));
    }

    [Fact]
    public async Task A_picture_cut_from_one_goal_and_pasted_into_another_stays_there_for_good()
    {
        long from = await MakeGoalAsync(ItemVisibility.Private);
        long to = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = from });
        await DescribeGoalAsync(from, Showing(picture));

        await DescribeGoalAsync(from, "Cut");
        await DescribeGoalAsync(to, Showing(picture));

        long pasted = await ShownInGoalAsync(to);
        Assert.NotEqual(picture, pasted);
        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([pasted], await StoredAsync());
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Omar).DownloadStatusAsync(pasted));
        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([pasted], await StoredAsync());
    }

    [Fact]
    public async Task An_editor_that_still_holds_the_address_it_pasted_keeps_showing_the_same_copy()
    {
        long from = await MakeGoalAsync(ItemVisibility.Public);
        long to = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = from });
        await DescribeGoalAsync(from, Showing(picture));
        await DescribeGoalAsync(to, Showing(picture));
        long pasted = await ShownInGoalAsync(to);

        await DescribeGoalAsync(to, "More. " + Showing(picture));
        Assert.Equal(pasted, await ShownInGoalAsync(to));

        await Of<IGoalService>(Cast.Sami).DeleteAsync(from, Ct);
        await DescribeGoalAsync(to, "Even more. " + Showing(picture));
        Assert.Equal(pasted, await ShownInGoalAsync(to));
        Assert.Equal([picture, pasted], await StoredAsync());
    }

    [Fact]
    public async Task A_picture_the_writer_may_not_read_is_not_copied_into_their_text()
    {
        IPrivateNoteService notes = Of<IPrivateNoteService>(Cast.Omar);
        long note = await notes.AddNoteAsync(Ct);
        long secret = await UploadAsync(Cast.Omar, new AttachmentPlace { PrivateNoteId = note });
        long goal = await MakeGoalAsync(ItemVisibility.Public);

        await DescribeGoalAsync(goal, Showing(secret));

        Assert.Equal([secret], await StoredAsync());
        Assert.Equal(HttpStatusCode.NotFound, await Files(Cast.Mona).DownloadStatusAsync(secret));
        Assert.DoesNotContain("<img", (await Of<IGoalService>(Cast.Mona).GetGoalAsync(goal, Ct)).DescriptionHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_picture_the_description_of_a_task_still_shows_is_removed_only_30_days_after_it_was_last_seen_there()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.DescribeAsync(task, Showing(picture));

        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([picture], await StoredAsync());

        await Cast.Mona.DescribeAsync(task, "Gone");
        await PassAsync(DeletionRetention.DAYS - 1);
        Assert.Equal([picture], await StoredAsync());
        await PassAsync(1);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task A_form_that_shows_a_goals_picture_gives_its_copy_one_that_outlives_both()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        await DescribeGoalAsync(goal, Showing(picture));
        long form = await Forms.OpenAsync(content => content.Introduction = Showing(picture));
        long introduced = ShownIn((await Forms.Of(Cast.Dina).GetFormAsync(form, Ct)).Introduction);

        long copy = await Forms.Of(Cast.Dina).CopyFormAsync(new CopyFormForm { FormId = form, ProjectId = Cast.ProjectId, Name = "Copy" }, Ct);

        long copied = ShownIn((await Forms.Of(Cast.Dina).GetFormAsync(copy, Ct)).Introduction);
        Assert.Equal([picture, introduced, copied], await StoredAsync());
        await Of<IGoalService>(Cast.Sami).DeleteAsync(goal, Ct);
        await Deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Goal, Id = goal }, Ct);
        await Forms.Of(Cast.Dina).DeleteFormAsync(form, Ct);
        await Deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Form, Id = form }, Ct);
        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([copied], await StoredAsync());
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Dina).DownloadStatusAsync(copied));
    }

    [Fact]
    public async Task Descriptions_of_templates_get_their_own_copy_of_a_goals_picture()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal });
        await DescribeGoalAsync(goal, Showing(picture));
        long projectTemplate = await CreateProjectTemplateAsync(ItemVisibility.Public);
        await DescribeTemplateAsync(projectTemplate, Showing(picture));
        long taskTemplate = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Description = Showing(picture) });

        await Of<IGoalService>(Cast.Sami).DeleteAsync(goal, Ct);
        await Deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Goal, Id = goal }, Ct);
        await PassAsync(DeletionRetention.DAYS);

        long[] shown = [ShownIn((await ProjectTemplates.GetTemplateAsync(projectTemplate, Ct)).Description), ShownIn((await Templates.FormAsync(Cast.Mona, taskTemplate)).Tasks[0].Description)];
        Assert.Equal(shown, await StoredAsync());
        foreach (long id in shown)
            Assert.Equal(HttpStatusCode.OK, await Files(Cast.Omar).DownloadStatusAsync(id));
    }

    [Fact]
    public async Task An_agent_reads_the_picture_of_a_form_only_while_the_form_takes_answers()
    {
        long form = await Forms.OpenAsync();
        long picture = await IntroduceAsync(form);
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.DescribeAsync(task, $"See [the banner](hasana:attachment/{picture})");
        AgentClientCalls.Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Dina.Browser);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        Assert.Contains("hero.png", await ReadTaskAsync(agent, task), StringComparison.Ordinal);

        await Forms.SetAudienceAsync(form, FormAudience.Nobody);

        Assert.DoesNotContain("hero.png", await ReadTaskAsync(agent, task), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Dina).DownloadStatusAsync(picture));

        static async Task<string> ReadTaskAsync(McpClient client, long taskId) => JsonSerializer.Serialize(await client.CallToolAsync("get_task", McpClientCalls.Args(new { taskId }), cancellationToken: Ct));
    }

    [Fact]
    public async Task A_blocked_picture_two_tasks_of_a_template_show_is_left_out_once()
    {
        long template = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch" }, new TemplateTaskForm { Key = -1, Depth = 1, Name = "Write" });
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { TaskTemplateId = template, IsInText = true });
        await Templates.SaveAsync((Cast.Mona, template), tasks => tasks.ForEach(task => task.Description = Showing(picture)));
        await SetScanAsync(picture, ScanState.Infected);

        Assert.Equal(["hero.png"], (await Templates.MakeAsync(Cast.Mona, template)).LeftOut.Files);
    }

    [Fact]
    public async Task Pictures_go_and_return_with_a_deleted_goal_and_are_removed_with_it()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Sami, new AttachmentPlace { GoalId = goal });
        await DescribeGoalAsync(goal, Showing(picture));

        await Of<IGoalService>(Cast.Sami).DeleteAsync(goal, Ct);
        Assert.Equal(HttpStatusCode.NotFound, await Files(Cast.Sami).DownloadStatusAsync(picture));
        await Deletions.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Goal, Id = goal }, Ct);
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Omar).DownloadStatusAsync(picture));

        await Of<IGoalService>(Cast.Sami).DeleteAsync(goal, Ct);
        await Deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Goal, Id = goal }, Ct);
        Assert.Empty(await StoredAsync());
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        DateTimeOffset now = Cast.Workspace.Server.Clock.GetUtcNow();
        Assert.True(await db.Jobs.AnyAsync(job => job.Type.Contains(nameof(ReleaseAttachmentContent)) && job.RunAt <= now, Ct));
    }

    [Fact]
    public async Task A_picture_in_a_goal_tells_its_page_once_it_is_added()
    {
        long goal = await MakeGoalAsync(ItemVisibility.Public);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Goal, goal), signal.SignalAsync);

        await signal.HearAsync(() => UploadAsync(Cast.Mona, new AttachmentPlace { GoalId = goal }));
    }

    [Fact]
    public async Task Whoever_added_a_picture_to_an_introduction_hears_of_it_while_writing()
    {
        long form = await Forms.OpenAsync();
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Dina.Browser).WatchAsync(new LiveItem(LiveItemKind.Drafts, Cast.Dina.Id), signal.SignalAsync);

        await signal.HearAsync(() => UploadAsync(Cast.Dina, new AttachmentPlace { FormId = form, IsInText = true }));
    }

    [Fact]
    public async Task An_introductions_picture_opens_for_everyone_who_may_send_the_form_and_goes_when_it_closes()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long form = await Forms.OpenAsync(projectId: secret);
        long picture = await IntroduceAsync(form);
        long unsaved = await UploadAsync(Cast.Dina, new AttachmentPlace { FormId = form, IsInText = true });

        Assert.Contains(AttachmentRoutes.ContentPathOf(picture), (await Forms.ReadAsync(Cast.Omar, form)).IntroductionHtml, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (await Files(Cast.Omar).DownloadStatusAsync(picture), await Files(Cast.Omar).DownloadStatusAsync(unsaved)));
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Dina).DownloadStatusAsync(unsaved));

        await Forms.SetAudienceAsync(form, FormAudience.Nobody);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (await Files(Cast.Omar).DownloadStatusAsync(picture), await Files(Cast.Mona).DownloadStatusAsync(picture)));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await Files(Cast.Dina).DownloadStatusAsync(picture), await Files(Cast.Sami).DownloadStatusAsync(picture)));
    }

    [Fact]
    public async Task Anyone_with_the_link_of_a_Public_form_sees_the_pictures_of_its_introduction_and_no_others()
    {
        long form = await OpenToAnyoneAsync();
        long picture = await IntroduceAsync(form);
        long unsaved = await UploadAsync(Cast.Dina, new AttachmentPlace { FormId = form, IsInText = true });
        Guid key = await Forms.KeyAsync(form);
        string address = PublicFormRoutes.PicturePathOf(new PublicFormPicture(key, picture));

        string html = (await Outside.GetPublicFormAsync(key, Ct)).Form.IntroductionHtml;
        Assert.Contains($"<img src=\"{address}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(AttachmentRoutes.PREFIX, html, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, await OutsideStatusAsync(address));
        Assert.Equal(HttpStatusCode.Unauthorized, await OutsideStatusAsync(AttachmentRoutes.ContentPathOf(picture)));
        Assert.Equal(HttpStatusCode.NotFound, await OutsideStatusAsync(PublicFormRoutes.PicturePathOf(new PublicFormPicture(key, unsaved))));
        Assert.Equal(HttpStatusCode.NotFound, await OutsideStatusAsync(PublicFormRoutes.PicturePathOf(new PublicFormPicture(Guid.NewGuid(), picture))));

        await SetScanAsync(picture, ScanState.Infected);
        Assert.Contains(BlockedFileMarkup.OpeningTagOf(ScanState.Infected, isImage: true) + "hero.png", (await Outside.GetPublicFormAsync(key, Ct)).Form.IntroductionHtml, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, await OutsideStatusAsync(address));

        await SetScanAsync(picture, ScanState.Ready);
        await Forms.SetAudienceAsync(form, FormAudience.Organisation);
        Assert.Equal(HttpStatusCode.NotFound, await OutsideStatusAsync(address));
    }

    [Fact]
    public async Task A_copied_form_shows_pictures_of_its_own()
    {
        long form = await Forms.OpenAsync();
        long picture = await IntroduceAsync(form);

        long copy = await Forms.Of(Cast.Dina).CopyFormAsync(new CopyFormForm { FormId = form, ProjectId = Cast.ProjectId, Name = "Copy" }, Ct);

        long copied = ShownIn((await Forms.Of(Cast.Dina).GetFormAsync(copy, Ct)).Introduction);
        Assert.NotEqual(picture, copied);
        await Forms.Of(Cast.Dina).DeleteFormAsync(form, Ct);
        await Deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Form, Id = form }, Ct);
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Dina).DownloadStatusAsync(copied));
        Assert.Equal([copied], await StoredAsync());
    }

    [Fact]
    public async Task A_task_made_from_a_template_shows_its_own_copy_which_stays_when_the_template_goes()
    {
        long template = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch" }, new TemplateTaskForm { Key = -1, Depth = 1, Name = "Write" });
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { TaskTemplateId = template, IsInText = true });
        TaskTemplateForm form = await Templates.FormAsync(Cast.Mona, template);
        foreach (TemplateTaskForm task in form.Tasks)
            await Templates.Of(Cast.Mona).DescribeTaskAsync(new TemplateTaskDescriptionForm { TemplateId = template, TemplateTaskId = task.Key, Description = Showing(picture) }, Ct);

        Assert.All((await Templates.FormAsync(Cast.Mona, template)).Tasks, task => Assert.Empty(task.Files));
        long made = await Templates.UseAsync(Cast.Mona, template);
        long subtask = Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(made, Ct)).Subtasks).Id;
        long copy = await CopiedToAsync(made);
        long subtaskCopy = await CopiedToAsync(subtask);
        Assert.Equal(3, new[] { picture, copy, subtaskCopy }.Distinct().Count());

        await Templates.Of(Cast.Mona).DeleteTemplateAsync(template, Ct);
        Assert.Equal(HttpStatusCode.NotFound, await Files(Cast.Mona).DownloadStatusAsync(picture));
        await Deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.TaskTemplate, Id = template }, Ct);
        Assert.Equal([copy, subtaskCopy], await StoredAsync());
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Mona).DownloadStatusAsync(copy));

        async Task<long> CopiedToAsync(long taskId)
        {
            TaskDetail detail = await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct);
            long shown = ShownIn(detail.Description);
            Assert.Equal([shown], detail.Attachments!.Select(file => file.Id));
            return shown;
        }
    }

    [Fact]
    public async Task A_picture_of_a_template_stays_while_any_of_its_tasks_shows_it_and_leaves_with_the_last()
    {
        long template = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch" });
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { TaskTemplateId = template, IsInText = true });
        await Templates.SaveAsync((Cast.Mona, template), tasks => tasks[1].Description = Showing(picture));
        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([picture], await StoredAsync());

        await Templates.SaveAsync((Cast.Mona, template), tasks => tasks.RemoveRange(1, 2));
        await PassAsync(DeletionRetention.DAYS);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task A_copied_Task_template_shows_pictures_of_its_own()
    {
        long template = await Templates.CreateAsync("Launch");
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { TaskTemplateId = template, IsInText = true });
        TaskTemplateForm form = await Templates.FormAsync(Cast.Mona, template);
        await Templates.Of(Cast.Mona).DescribeTaskAsync(new TemplateTaskDescriptionForm { TemplateId = template, TemplateTaskId = form.Tasks[0].Key, Description = Showing(picture) }, Ct);

        SavedTaskTemplate copy = await Templates.Of(Cast.Mona).CopyTemplateAsync(new CopyTaskTemplateForm { TemplateId = template, ProjectId = Cast.ProjectId }, Ct);

        TemplateTaskForm copied = (await Templates.FormAsync(Cast.Mona, copy.TemplateId)).Tasks[0];
        Assert.Empty(copied.Files);
        Assert.NotEqual(picture, ShownIn(copied.Description));
        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([picture, ShownIn(copied.Description)], await StoredAsync());
    }

    [Fact]
    public async Task A_picture_in_a_Private_project_template_is_refused_to_others()
    {
        long template = await CreateProjectTemplateAsync(ItemVisibility.Private);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { ProjectTemplateId = template });
        await DescribeTemplateAsync(template, Showing(picture));

        Assert.Contains(AttachmentRoutes.ContentPathOf(picture), (await ProjectTemplates.GetTemplateAsync(template, Ct)).DescriptionHtml, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (await Files(Cast.Sami).DownloadStatusAsync(picture), await Files(Cast.Omar).DownloadStatusAsync(picture)));
    }

    [Fact]
    public async Task A_project_made_from_a_template_has_its_own_copies_in_its_description_and_forms()
    {
        long template = await CreateProjectTemplateAsync(ItemVisibility.Public);
        long picture = await UploadAsync(Cast.Mona, new AttachmentPlace { ProjectTemplateId = template });
        await DescribeTemplateAsync(template, Showing(picture));
        long inForm = await UploadAsync(Cast.Mona, new AttachmentPlace { ProjectTemplateId = template });
        IProjectTemplatePartService parts = Of<IProjectTemplatePartService>(Cast.Mona);
        long part = await parts.CreateFormAsync(new NewTemplateFormForm { TemplateId = template, Name = "Banner request" }, Ct);
        TemplateFormDetail held = await parts.GetFormAsync(part, Ct);
        held.Content.Introduction = Showing(inForm);
        await parts.SaveFormAsync(new TemplateFormContentForm { Content = held.Content, Version = held.Version }, Ct);
        await PassAsync(DeletionRetention.DAYS);

        long project = (await ProjectTemplates.CreateProjectAsync(new ProjectFromTemplateForm { TemplateId = template, Name = "Autumn", TeamId = Cast.ArtId, OwnerId = Cast.Mona.Id }, Ct)).ProjectId;
        await ProjectTemplates.DeleteTemplateAsync(template, Ct);
        await Deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.ProjectTemplate, Id = template }, Ct);

        ProjectOverview overview = await Of<IProjectOverviewService>(Cast.Omar).GetOverviewAsync(project, Ct);
        FormSummary form = Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(project, Ct)).Forms);
        long[] own = await StoredAsync();
        Assert.Equal(2, own.Length);
        Assert.DoesNotContain(picture, own);
        Assert.Empty(overview.KeyResources);
        long described = Assert.Single(own, id => overview.DescriptionHtml.Contains(AttachmentRoutes.ContentPathOf(id), StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.OK, await Files(Cast.Omar).DownloadStatusAsync(described));
        Assert.Equal(own.Except([described]), [ShownIn((await Forms.Of(Cast.Dina).GetFormAsync(form.Id, Ct)).Introduction)]);
    }

    [Fact]
    public async Task A_project_saved_as_a_template_gives_it_the_pictures_of_its_forms()
    {
        long form = await Forms.OpenAsync();
        long picture = await IntroduceAsync(form);

        long template = await ProjectTemplates.SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = Cast.ProjectId, Name = "Campaign", TeamId = Cast.ArtId, Visibility = ItemVisibility.Public }, Ct);

        IProjectTemplatePartService parts = Of<IProjectTemplatePartService>(Cast.Mona);
        TemplateFormSummary kept = Assert.Single((await parts.GetPartsAsync(template, Ct)).Forms);
        long copied = ShownIn((await parts.GetFormAsync(kept.Id, Ct)).Content.Introduction);
        Assert.Equal([picture, copied], await StoredAsync());

        await parts.DeletePartAsync(kept.Id, Ct);
        await PassAsync(DeletionRetention.DAYS);
        Assert.Equal([picture], await StoredAsync());
    }

    private T Of<T>(TestWorkspace.Member member) where T : notnull => Cast.Workspace.Server.Api<T>(member.Browser);

    private AttachmentCalls Files(TestWorkspace.Member member) => new(Cast.Workspace, member);

    private Task<long> UploadAsync(TestWorkspace.Member member, AttachmentPlace place) => Files(member).UploadAsync(place, "hero.png");

    /// <summary>A text that shows <paramref name="pictures" /> between words.</summary>
    private static string Showing(params long[] pictures) => string.Join("\n\n", pictures.Select(id => $"Like this:\n\n![hero.png](hasana:attachment/{id})"));

    /// <summary>The id of the one picture <paramref name="text" /> shows.</summary>
    private static long ShownIn(string text)
    {
        const string address = "hasana:attachment/";
        int start = text.IndexOf(address, StringComparison.Ordinal) + address.Length;
        return long.Parse(text[start..text.IndexOf(')', start)], System.Globalization.CultureInfo.InvariantCulture);
    }

    private Task<long> MakeGoalAsync(ItemVisibility visibility) =>
        Of<IGoalService>(Cast.Sami).CreateGoalAsync(new NewGoalForm { Name = "Runway", TeamId = Cast.ArtId, Visibility = visibility, Period = PERIOD }, Ct);

    private async Task<long> ShownInGoalAsync(long goal) => ShownIn((await Of<IGoalService>(Cast.Mona).GetGoalAsync(goal, Ct)).Description);

    private Task DescribeGoalAsync(long goal, string description) => Of<IGoalService>(Cast.Mona).DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = description }, Ct);

    private Task<long> CreateProjectTemplateAsync(ItemVisibility visibility) =>
        ProjectTemplates.CreateTemplateAsync(new NewProjectTemplateForm { Name = "Campaign", TeamId = Cast.ArtId, Visibility = visibility }, Ct);

    private Task DescribeTemplateAsync(long template, string description) => ProjectTemplates.DescribeTemplateAsync(new ProjectTemplateDescriptionForm { TemplateId = template, Description = description }, Ct);

    /// <summary>Puts a new picture in the introduction of the Form.</summary>
    private async Task<long> IntroduceAsync(long form)
    {
        long picture = await UploadAsync(Cast.Dina, new AttachmentPlace { FormId = form, IsInText = true });
        await Forms.ChangeAsync(form, content => content.Introduction = Showing(picture));
        return picture;
    }

    /// <summary>Lets <paramref name="days" /> go by and runs the clean-up.</summary>
    private async Task PassAsync(int days)
    {
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(days));
        await Cast.Workspace.Server.RunCheckAsync<LeftTextPictureWorker>();
    }

    private async Task<HttpStatusCode> OutsideStatusAsync(string address)
    {
        using HttpClient client = Cast.Workspace.Server.CreateOutsideClient();
        using HttpResponseMessage response = await client.GetAsync(address, Ct);
        return response.StatusCode;
    }

    private async Task LimitToOneMegabyteAsync()
    {
        OrganisationSettingsForm changed = (await Settings.GetAsync(Ct)).ToForm();
        changed.AttachmentSizeLimitMegabytes = 1;
        await Settings.ChangeAsync(changed, Ct);
    }

    /// <summary>Marks the picture straight in the database, as a scan would.</summary>
    private async Task SetScanAsync(long picture, ScanState scan)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await db.Attachments.Where(file => file.Id == picture).ExecuteUpdateAsync(setters => setters.SetProperty(file => file.Scan, scan), Ct);
    }

    /// <summary>The ids of every attachment the database still holds.</summary>
    private async Task<long[]> StoredAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.Attachments.IgnoreQueryFilters().OrderBy(file => file.Id).Select(file => file.Id).ToArrayAsync(Ct);
    }
}
