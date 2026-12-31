using System.Net;
using System.Net.Http.Headers;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class AttachmentTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int MEGABYTE = 1024 * 1024;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        await SeedWorkspaceAsync();
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_file_added_to_a_task_is_listed_read_back_and_recorded()
    {
        long id = await UploadAsync(_mona, ("hero.png", [7, 8, 9]));

        AttachmentView listed = Assert.Single((await DetailAsync()).Attachments!);
        Assert.Equal((id, "hero.png", 3L, false, "Mona Al-Saud", true), (listed.Id, listed.Name, listed.Size, listed.HasSmallCopy, listed.AddedBy!.Name, listed.CanRemove));
        using HttpResponseMessage response = await Files(_sara).DownloadAsync(id);
        Assert.Equal([7, 8, 9], await response.Content.ReadAsByteArrayAsync(Ct));
        Assert.Contains((ActivityKind.AttachmentAdded, null, "hero.png"), await HistoryAsync());
    }

    [Fact]
    public async Task Two_files_of_one_name_are_both_kept()
    {
        long first = await UploadAsync(_mona, ("hero.png", [1]));
        long second = await UploadAsync(_mona, ("hero.png", [2]));

        Assert.Equal([first, second], (await DetailAsync()).Attachments!.Select(attachment => attachment.Id));
        using HttpResponseMessage response = await Files(_mona).DownloadAsync(first);
        Assert.Equal([1], await response.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(2, (await TaskStorageKeysAsync()).Count);
    }

    [Fact]
    public async Task A_link_is_an_attachment_titled_by_its_name_or_its_address()
    {
        await LinkAsync(_mona, ("https://drive.example/hero", "The hero"));
        await LinkAsync(_mona, (" http://drive.example/villain ", string.Empty));

        IReadOnlyList<AttachmentView> links = (await DetailAsync()).Attachments!;
        Assert.Equal(
            [("The hero", "https://drive.example/hero"), ("http://drive.example/villain", "http://drive.example/villain")],
            links.Select(link => (link.Name, link.Address)));
        Assert.Equal(HttpStatusCode.NotFound, await Files(_mona).DownloadStatusAsync(links[0].Id));
        Assert.Empty(await TaskStorageKeysAsync());
    }

    [Theory]
    [InlineData("drive.example/hero", "https://drive.example/hero")]
    [InlineData(" WWW.drive.example:8080?a=1#b ", "https://WWW.drive.example:8080?a=1#b")]
    [InlineData("youtube.com/@channel", "https://youtube.com/@channel")]
    [InlineData("موقع.example", "https://موقع.example")]
    public async Task A_link_typed_without_a_scheme_goes_over_https(string typed, string address)
    {
        await LinkAsync(_mona, (typed, string.Empty));

        AttachmentView link = Assert.Single((await DetailAsync()).Attachments!);
        Assert.Equal((address, address), (link.Name, link.Address));
    }

    [Fact]
    public async Task A_link_that_is_too_long_once_it_has_its_scheme_is_refused()
    {
        string typed = "drive.example/".PadRight(Attachment.MAX_URL_LENGTH, 'a');

        await TestWorkspace.AssertRefusedAsync(Refusal.LinkTooLong, () => LinkAsync(_mona, (typed, "The hero")));
    }

    [Theory]
    [InlineData("javascript:alert(1)", Refusal.InvalidLink)]
    [InlineData("data:text/html,<script>alert(1)</script>", Refusal.InvalidLink)]
    [InlineData("file:///etc/passwd", Refusal.InvalidLink)]
    [InlineData("ftp://drive.example/hero", Refusal.InvalidLink)]
    [InlineData("/api/app/attachments/1", Refusal.InvalidLink)]
    [InlineData("not an address", Refusal.InvalidLink)]
    [InlineData("nowhere", Refusal.InvalidLink)]
    [InlineData("mona@drive.example", Refusal.InvalidLink)]
    [InlineData(" ", Refusal.MissingLink)]
    public async Task A_link_is_an_http_or_https_address(string url, Refusal refusal)
    {
        await TestWorkspace.AssertRefusedAsync(refusal, () => LinkAsync(_mona, (url, "The hero")));

        Assert.Empty((await DetailAsync()).Attachments!);
    }

    [Theory]
    [InlineData("hero.png", "image/png")]
    [InlineData("HERO.JPG", "image/jpeg")]
    [InlineData("take.mp4", "video/mp4")]
    [InlineData("theme.mp3", "audio/mpeg")]
    public async Task A_picture_audio_or_video_is_shown_and_may_run_nothing(string name, string contentType)
    {
        long id = await UploadAsync(_mona, name);

        using HttpResponseMessage response = await Files(_mona).DownloadAsync(id);

        Assert.Equal((contentType, "inline", "nosniff"), (response.Content.Headers.ContentType!.MediaType, response.Content.Headers.ContentDisposition!.DispositionType, Header(response, "X-Content-Type-Options")));
        Assert.StartsWith("default-src 'none'", Header(response, "Content-Security-Policy"));
    }

    [Theory]
    [InlineData("page.html")]
    [InlineData("script.js")]
    [InlineData("feed.xml")]
    [InlineData("page.xhtml")]
    [InlineData("photo.png.html")]
    [InlineData("notes")]
    public async Task Anything_that_could_run_in_the_page_is_only_downloaded(string name)
    {
        long id = await UploadAsync(_mona, name);

        using HttpResponseMessage response = await Files(_mona).DownloadAsync(id);

        Assert.Equal(("application/octet-stream", "attachment", "nosniff"), (response.Content.Headers.ContentType!.MediaType, response.Content.Headers.ContentDisposition!.DispositionType, Header(response, "X-Content-Type-Options")));
        Assert.Contains("sandbox", Header(response, "Content-Security-Policy"));
    }

    [Fact]
    public async Task An_SVG_is_shown_as_a_picture_and_opened_directly_it_is_sandboxed()
    {
        long id = await UploadAsync(_mona, "drawing.svg");

        using HttpResponseMessage response = await Files(_mona).DownloadAsync(id);

        Assert.Equal(("image/svg+xml", "inline", "nosniff"), (response.Content.Headers.ContentType!.MediaType, response.Content.Headers.ContentDisposition!.DispositionType, Header(response, "X-Content-Type-Options")));
        string policy = Header(response, "Content-Security-Policy");
        Assert.StartsWith("default-src 'none'", policy);
        Assert.EndsWith("; sandbox", policy);
        Assert.DoesNotContain("script-src", policy);
    }

    [Theory]
    [InlineData("hero.png")]
    [InlineData("drawing.svg")]
    public async Task Any_file_can_be_saved_instead_of_shown(string name)
    {
        long id = await UploadAsync(_mona, name);

        using HttpResponseMessage response = await Files(_mona).Client.GetAsync(AttachmentRoutes.DownloadPathOf(id), Ct);

        Assert.Equal(("attachment", name), (response.Content.Headers.ContentDisposition!.DispositionType, response.Content.Headers.ContentDisposition.FileNameStar));
        Assert.Contains("sandbox", Header(response, "Content-Security-Policy"));
    }

    [Theory]
    [InlineData("تقرير الربيع.pdf", "تقرير الربيع.pdf")]
    [InlineData("..\\..\\secrets\\hero.png", "hero.png")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("a\r\nSet-Cookie: x=1.txt", "aSet-Cookie: x=1.txt")]
    [InlineData("invoice‮gnp.exe", "invoicegnp.exe")]
    [InlineData("..", "attachment")]
    public async Task A_name_is_kept_as_typed_but_for_folders_and_invisible_controls(string sent, string kept)
    {
        long id = await UploadAsync(_mona, sent);

        Assert.Equal(kept, Assert.Single((await DetailAsync()).Attachments!).Name);
        using HttpResponseMessage response = await Files(_mona).DownloadAsync(id);
        Assert.Equal(kept, response.Content.Headers.ContentDisposition!.FileNameStar);
    }

    [Fact]
    public async Task A_part_of_a_video_can_be_asked_for()
    {
        long id = await UploadAsync(_mona, ("take.mp4", [1, 2, 3, 4, 5]));
        using HttpRequestMessage request = new(HttpMethod.Get, AttachmentRoutes.ContentPathOf(id));
        request.Headers.Range = new RangeHeaderValue(1, 2);

        using HttpResponseMessage response = await Files(_mona).Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal([2, 3], await response.Content.ReadAsByteArrayAsync(Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_size_limit_holds_whether_or_not_the_length_is_told_up_front(bool isLengthTold)
    {
        await StartAgainAsync();
        await LimitToAsync(1);
        Assert.Equal(MEGABYTE, await Files(_mona).Service.GetSizeLimitAsync(Ct));

        await SendAsync(MEGABYTE);
        await TestWorkspace.AssertRefusedAsync(Refusal.AttachmentTooLarge, () => SendAsync(MEGABYTE + 1));

        Assert.Equal(MEGABYTE, Assert.Single((await DetailAsync()).Attachments!).Size);
        Assert.Single(_workspace.Server.Files.Keys);
        return;

        Task<long> SendAsync(int size)
        {
            byte[] content = new byte[size];
            HttpContent body = isLengthTold ? new ByteArrayContent(content) : new StreamContent(new UnmeasuredStream(content));
            return Files(_mona).UploadAsync(new AttachmentPlace { TaskId = _task }, ("take.mov", body));
        }
    }

    [Fact]
    public async Task A_file_goes_on_a_comment_as_it_is_posted_and_is_listed_among_the_tasks_attachments()
    {
        long draft = await DraftAsync(_sara, "hero.png");
        Assert.Empty((await DetailAsync()).Attachments!);
        Assert.Equal(HttpStatusCode.OK, await Files(_sara).DownloadStatusAsync(draft));
        Assert.Equal(HttpStatusCode.NotFound, await Files(_mona).DownloadStatusAsync(draft));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(_mona).Service.RemoveAsync(draft, Ct));

        NewCommentForm form = new() { TaskId = _task, AttachmentIds = [draft], Links = [new NewLinkForm { Url = "https://drive.example/hero" }] };
        await Comments(_sara).AddCommentAsync(form, Ct);

        CommentView comment = Assert.Single(await Comments(_mona).GetCommentsAsync(_task, Ct));
        Assert.Equal(["hero.png", "https://drive.example/hero"], comment.Attachments!.Select(attachment => attachment.Name));
        Assert.Equal(comment.Attachments!.Select(attachment => (attachment.Id, (long?)comment.Id)), (await DetailAsync()).Attachments!.Select(attachment => (attachment.Id, attachment.CommentId)));
        Assert.Equal(HttpStatusCode.OK, await Files(_mona).DownloadStatusAsync(draft));
        Assert.DoesNotContain(await HistoryAsync(), entry => entry.Kind == ActivityKind.AttachmentAdded);
    }

    [Fact]
    public async Task A_comment_takes_only_the_authors_own_uploads_for_that_task_once()
    {
        long other = await _mona.QuickAddAsync(_project, "Colour the hero");
        long monas = await DraftAsync(_mona, "monas.png");
        long elsewhere = await Files(_sara).UploadAsync(new AttachmentPlace { TaskId = other, IsForComment = true }, "elsewhere.png");
        long onTask = await UploadAsync(_sara, "task.png");
        long posted = await DraftAsync(_sara, "posted.png");
        await PostAsync(_sara, posted);

        foreach (long id in new[] { monas, elsewhere, onTask, posted })
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => PostAsync(_sara, id));

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => Comments(_sara).AddCommentAsync(new NewCommentForm { TaskId = _task }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidLink,
            () => Comments(_sara).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "See", Links = [new NewLinkForm { Url = "javascript:alert(1)" }] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment,
            () => Files(_sara).Service.AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { TaskId = _task, IsForComment = true }, Url = "https://drive.example" }, Ct));
        Assert.Single(await Comments(_mona).GetCommentsAsync(_task, Ct));
    }

    [Fact]
    public async Task A_deleted_comments_files_are_read_by_nobody_until_it_is_restored()
    {
        long id = await DraftAsync(_sara, "hero.png");
        long comment = await PostAsync(_sara, id);

        await Comments(_sara).DeleteCommentAsync(comment, Ct);

        foreach (TestWorkspace.Member member in new[] { _sara, _mona, _workspace.Admin })
            Assert.Equal(HttpStatusCode.NotFound, await Files(member).DownloadStatusAsync(id));

        Assert.Empty((await DetailAsync()).Attachments!);
        Assert.All(await Comments(_sara).GetCommentsAsync(_task, Ct), view => Assert.Empty(view.Attachments ?? []));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(_sara).Service.RemoveAsync(id, Ct));

        await Comments(_sara).RestoreCommentAsync(comment, Ct);
        Assert.Equal(HttpStatusCode.OK, await Files(_mona).DownloadStatusAsync(id));
        Assert.Single((await DetailAsync()).Attachments!);
    }

    [Fact]
    public async Task A_comments_file_is_taken_off_by_its_author_only()
    {
        await StartAgainAsync(shouldRunJobs: true);
        long id = await DraftAsync(_sara, "hero.png");
        await PostAsync(_sara, id);
        Assert.False(Assert.Single((await DetailAsync()).Attachments!).CanRemove);
        await TestWorkspace.AssertRefusedAsync(Refusal.AttachmentChangeNotAllowed, () => Files(_mona).Service.RemoveAsync(id, Ct));

        await Files(_sara).Service.RemoveAsync(id, Ct);

        Assert.Empty((await DetailAsync()).Attachments!);
        await PurgeAsync(id);
        await _workspace.RunJobsUntilFilesKeptAsync(0);
    }

    [Fact]
    public async Task The_last_attachment_of_a_comment_without_words_stays()
    {
        long[] ids = [await DraftAsync(_sara, "hero.png"), await DraftAsync(_sara, "villain.png")];
        await Comments(_sara).AddCommentAsync(new NewCommentForm { TaskId = _task, AttachmentIds = [.. ids] }, Ct);

        await Files(_sara).Service.RemoveAsync(ids[0], Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.LastInComment, () => Files(_sara).Service.RemoveAsync(ids[1], Ct));
        Assert.Equal(ids[1], Assert.Single((await DetailAsync()).Attachments!).Id);
    }

    [Fact]
    public async Task A_file_nobody_reads_the_task_of_cannot_be_told_from_a_missing_one()
    {
        long id = await UploadAsync(_mona, "hero.png");

        using HttpResponseMessage hidden = await Files(_omar).DownloadAsync(id);
        using HttpResponseMessage missing = await Files(_omar).DownloadAsync(TestWorkspace.UNKNOWN_ID);
        using HttpResponseMessage anonymous = await _workspace.Server.CreateClient().GetAsync(AttachmentRoutes.ContentPathOf(id), Ct);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.Unauthorized), (hidden.StatusCode, missing.StatusCode, anonymous.StatusCode));
        Assert.Equal(await missing.Content.ReadAsStringAsync(Ct), await hidden.Content.ReadAsStringAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => UploadAsync(_omar, "intruder.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => DraftAsync(_omar, "intruder.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => LinkAsync(_omar, ("https://drive.example", string.Empty)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(_omar).Service.RemoveAsync(id, Ct));
        Assert.Single(await TaskStorageKeysAsync());
    }

    [Fact]
    public async Task A_reviewer_and_a_follower_read_the_tasks_files_and_comment_with_files_but_do_not_change_the_task()
    {
        long id = await UploadAsync(_mona, "hero.png");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { TeamId = _engineering }] }, Ct);
        DeliverableView asked = Assert.Single((await _mona.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables);
        await _omar.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = asked.Id, TargetId = _omar.Id }, Ct);

        Assert.Equal(HttpStatusCode.OK, await Files(_omar).DownloadStatusAsync(id));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => UploadAsync(_omar, "mine.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Files(_omar).Service.RemoveAsync(id, Ct));
        await PostAsync(_omar, await DraftAsync(_omar, "note.png"));

        await _omar.Followers.FollowTaskAsync(_task, Ct);
        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        Assert.Equal(HttpStatusCode.OK, await Files(_omar).DownloadStatusAsync(id));

        await _omar.Followers.UnfollowTaskAsync(_task, Ct);
        Assert.Equal(HttpStatusCode.NotFound, await Files(_omar).DownloadStatusAsync(id));
    }

    [Fact]
    public async Task Taking_a_file_off_records_it_and_keeps_the_file_until_an_admin_purges_it()
    {
        await StartAgainAsync(shouldRunJobs: true);
        long id = await UploadAsync(_mona, "hero.png");

        await Files(_sara).Service.RemoveAsync(id, Ct);

        Assert.Empty((await DetailAsync()).Attachments!);
        Assert.Equal(HttpStatusCode.NotFound, await Files(_mona).DownloadStatusAsync(id));
        Assert.Contains((ActivityKind.AttachmentRemoved, "hero.png", null), await HistoryAsync());
        Assert.Single(_workspace.Server.Files.Keys);
        await PurgeAsync(id);
        await _workspace.RunJobsUntilFilesKeptAsync(0);
    }

    [Fact]
    public async Task An_upload_nobody_posts_is_forgotten_after_a_day_and_a_posted_one_is_not()
    {
        await StartAgainAsync(shouldRunJobs: true);
        await DraftAsync(_sara, "abandoned.png");
        long posted = await DraftAsync(_sara, "posted.png");
        await PostAsync(_sara, posted);
        await UploadAsync(_mona, "task.png");

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));

        await _workspace.RunJobsUntilFilesKeptAsync(2);
        Assert.Equal(2, (await DetailAsync()).Attachments!.Count);
        Assert.Equal(HttpStatusCode.OK, await Files(_mona).DownloadStatusAsync(posted));
    }

    [Fact]
    public async Task A_closed_task_still_takes_files_and_stays_closed()
    {
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        long id = await UploadAsync(_mona, "late.png");
        await Files(_mona).Service.RemoveAsync(id, Ct);

        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Of_two_people_taking_one_file_off_at_once_one_is_told_it_is_gone()
    {
        long id = await UploadAsync(_mona, "hero.png");

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => Files(_mona).Service.RemoveAsync(id, Ct)),
            TestWorkspace.OutcomeAsync(() => Files(_sara).Service.RemoveAsync(id, Ct)));

        Assert.Equal([null, Refusal.UnknownAttachment], outcomes.Order());
        Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.AttachmentRemoved);
    }

    [Fact]
    public async Task One_upload_goes_on_one_of_two_comments_posted_at_once()
    {
        long id = await DraftAsync(_sara, "hero.png");

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => PostAsync(_sara, id)), TestWorkspace.OutcomeAsync(() => PostAsync(_sara, id)));

        Assert.Equal([null, Refusal.UnknownAttachment], outcomes.Order());
        Assert.Single(await Comments(_mona).GetCommentsAsync(_task, Ct));
    }

    [Fact]
    public async Task Rich_text_shows_an_attached_picture_in_place_to_those_who_read_it()
    {
        long picture = await UploadAsync(_mona, "hero.png");
        long document = await UploadAsync(_mona, "brief.pdf");
        string markdown = $"![x](hasana:attachment/{picture}) ![x](hasana:attachment/{document}) [x](hasana:attachment/{picture})";

        await _mona.DescribeAsync(_task, markdown);

        string source = AttachmentRoutes.ContentPathOf(picture);
        string html = (await DetailAsync()).DescriptionHtml;
        Assert.Contains($"<a href=\"{source}\" class=\"mention\" dir=\"auto\" target=\"_blank\" rel=\"noopener\" data-viewer=\"{picture}\"><img src=\"{source}\" loading=\"lazy\" alt=\"hero.png\" data-size=\"medium\"></a>", html);
        Assert.Contains($"<a href=\"{AttachmentRoutes.ContentPathOf(document)}\" class=\"mention\" dir=\"auto\" target=\"_blank\" rel=\"noopener\">brief.pdf</a>", html);
        Assert.Contains($"rel=\"noopener\" data-viewer=\"{picture}\">hero.png</a>", html);

        long note = await _omar.QuickAddAsync(await _omar.CreateProjectAsync("Platform", _engineering), "Note");
        await _omar.DescribeAsync(note, markdown);
        string elsewhere = (await _omar.Tasks.GetTaskAsync(note, Ct)).DescriptionHtml;
        Assert.DoesNotContain("<img", elsewhere);
        Assert.DoesNotContain("hero.png", elsewhere);
        Assert.Contains("data-kind=\"attachment\"", elsewhere);
    }

    [Theory]
    [InlineData("", "", "medium")]
    [InlineData("?size=small", "?size=small", "small")]
    [InlineData("?size=medium", "?size=medium", "medium")]
    [InlineData("?SIZE=Full", "?size=full", "full")]
    [InlineData("?size=huge", "", "medium")]
    [InlineData("?size=1", "", "medium")]
    [InlineData("?width=20", "", "medium")]
    [InlineData("?size=1/4", "", "medium")]
    public async Task A_picture_keeps_the_size_its_address_carries_and_is_medium_without_one_of_the_three(string written, string kept, string shown)
    {
        long picture = await UploadAsync(_mona, "hero.png");

        await _mona.DescribeAsync(_task, $"![x](hasana:attachment/{picture}{written})");

        TaskDetail detail = await DetailAsync();
        Assert.Equal($"![hero.png](hasana:attachment/{picture}{kept})", detail.Description);
        Assert.Contains($"<img src=\"{AttachmentRoutes.ContentPathOf(picture)}\" loading=\"lazy\" alt=\"hero.png\" data-size=\"{shown}\">", detail.DescriptionHtml);
    }

    [Fact]
    public async Task Audio_in_a_text_is_a_player_that_does_not_start_by_itself_and_video_is_a_link()
    {
        long audio = await UploadAsync(_mona, "call.mp3");
        long video = await UploadAsync(_mona, "demo.mp4");

        await _mona.DescribeAsync(_task, $"![x](hasana:attachment/{audio}) ![x](hasana:attachment/{video}) [x](hasana:attachment/{audio})");

        string html = (await DetailAsync()).DescriptionHtml;
        string source = AttachmentRoutes.ContentPathOf(audio);
        string link = $"<a href=\"{source}\" class=\"mention\" dir=\"auto\" target=\"_blank\" rel=\"noopener\" data-viewer=\"{audio}\">call.mp3</a>";
        Assert.Contains($"<span class=\"audio-file\">{link}<audio src=\"{source}\" controls preload=\"none\" aria-label=\"call.mp3\"></audio></span>", html);
        Assert.Contains($" {link}</p>", html);
        Assert.Contains($"href=\"{AttachmentRoutes.ContentPathOf(video)}\" class=\"mention\" dir=\"auto\" target=\"_blank\" rel=\"noopener\" data-viewer=\"{video}\">demo.mp4</a>", html);
        Assert.DoesNotContain("autoplay", html);
        Assert.DoesNotContain("<video", html);
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out IEnumerable<string>? values) || response.Content.Headers.TryGetValues(name, out values) ? string.Join(", ", values) : string.Empty;

    private async Task StartAgainAsync(bool shouldRunJobs = false)
    {
        await _workspace.DisposeAsync();
        _workspace = shouldRunJobs
            ? await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers)
            : await TestWorkspace.StartAloneAsync(postgres);
        await SeedWorkspaceAsync();
    }

    private async Task SeedWorkspaceAsync()
    {
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    private async Task<List<string>> TaskStorageKeysAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        List<string> keys = await db.Attachments
            .AsNoTracking()
            .Where(attachment => attachment.TaskId == _task && attachment.StorageKey != null)
            .Select(attachment => attachment.StorageKey!)
            .ToListAsync(Ct);
        return keys.Where(_workspace.Server.Files.Contains).ToList();
    }

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_workspace, member);

    private Task<long> UploadAsync(TestWorkspace.Member member, string name) => Files(member).UploadAsync(new AttachmentPlace { TaskId = _task }, name);

    private Task<long> UploadAsync(TestWorkspace.Member member, (string Name, byte[] Content) file) =>
        Files(member).UploadAsync(new AttachmentPlace { TaskId = _task }, (file.Name, new ByteArrayContent(file.Content)));

    private Task<long> DraftAsync(TestWorkspace.Member member, string name) => Files(member).UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, name);

    private Task<long> LinkAsync(TestWorkspace.Member member, (string Url, string Name) link) =>
        Files(member).Service.AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { TaskId = _task }, Url = link.Url, Name = link.Name }, Ct);

    private ICommentService Comments(TestWorkspace.Member member) => _workspace.Server.Api<ICommentService>(member.Browser);

    private Task<long> PostAsync(TestWorkspace.Member member, long draft) =>
        Comments(member).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "Here", AttachmentIds = [draft] }, Ct);

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

    private async Task<IReadOnlyList<(ActivityKind Kind, string? From, string? To)>> HistoryAsync() =>
        (await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct)).Select(entry => (entry.Kind, entry.From, entry.To)).ToList();

    private async Task LimitToAsync(int megabytes)
    {
        IOrganisationSettingsService settings = _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.AttachmentSizeLimitMegabytes = megabytes;
        await settings.ChangeAsync(form, Ct);
    }

    /// <summary>Purges the attachment from the deleted list as a workspace admin.</summary>
    private Task PurgeAsync(long attachmentId) =>
        _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = attachmentId }, Ct);
}
