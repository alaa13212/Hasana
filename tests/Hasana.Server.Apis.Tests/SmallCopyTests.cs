using System.Net;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Jobs;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Hasana.Server.Apis.Tests;

/// <summary>The small copies of pictures that lists of attachments show.</summary>
public sealed class SmallCopyTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string ENDING = ".small";

    private static readonly byte[] PICTURE = TestPictures.Png(800, 400);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeClamAv _clamAv = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync() => await SeedAsync(await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers));

    public async ValueTask DisposeAsync()
    {
        await _workspace.DisposeAsync();
        _clamAv.Dispose();
    }

    [Fact]
    public async Task A_picture_gets_a_small_copy_beside_it_for_those_who_may_read_the_picture()
    {
        long id = await UploadAsync("hero.png", PICTURE);
        Assert.False((await ListedAsync(id)).HasSmallCopy);
        Assert.Equal(HttpStatusCode.NotFound, await SmallStatusAsync(_mona, id));

        await UntilCopiedAsync(id);

        using HttpResponseMessage answer = await SmallAsync(_mona, id);
        Assert.Equal(("image/webp", "inline"), (answer.Content.Headers.ContentType!.MediaType, answer.Content.Headers.ContentDisposition!.DispositionType));
        Assert.Equal("nosniff", Assert.Single(answer.Headers.GetValues("X-Content-Type-Options")));
        using SKBitmap copy = SKBitmap.Decode(await answer.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal((256, 128), (copy.Width, copy.Height));
        Assert.Equal(HttpStatusCode.NotFound, await SmallStatusAsync(_omar, id));
        string key = await KeyAsync(id);
        Assert.Equal([key, key + ENDING], _workspace.Server.Files.Keys.Order());
        using HttpResponseMessage original = await Files(_mona).DownloadAsync(id);
        Assert.Equal(PICTURE, await original.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task The_list_is_told_when_the_small_copy_is_there()
    {
        long id = await UploadAsync("hero.png", PICTURE);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _task), signal.SignalAsync);
        await signal.DrainAsync();

        await UntilCopiedAsync(id);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task With_a_scanner_the_copy_waits_until_the_picture_is_found_clean()
    {
        await UseAsync(builder => builder.UseSetting(FakeClamAv.SETTING, _clamAv.Address));
        _clamAv.Held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        long id = await UploadAsync("hero.png", PICTURE);
        await UntilAsync(() => Task.FromResult(_clamAv.Received.IsCompleted));
        Assert.Empty(await CopyJobsAsync());
        Assert.Single(_workspace.Server.Files.Keys);

        _clamAv.Held.SetResult();
        await UntilCopiedAsync(id);

        Assert.Equal(HttpStatusCode.OK, await SmallStatusAsync(_mona, id));
    }

    [Theory]
    [InlineData("drawing.svg")]
    [InlineData("photo.avif")]
    [InlineData("take.mp4")]
    [InlineData("brief.pdf")]
    [InlineData("notes.docx")]
    public async Task A_file_of_another_kind_gets_none(string name)
    {
        await UploadAsync(name, PICTURE);

        Assert.Empty(await CopyJobsAsync());
    }

    [Fact]
    public async Task Broken_and_huge_pictures_keep_the_icon_and_the_next_picture_gets_its_copy()
    {
        long broken = await UploadAsync("broken.png", PICTURE[..(PICTURE.Length / 2)]);
        long huge = await UploadAsync("huge.png", TestPictures.HUGE);
        long next = await UploadAsync("next.png", PICTURE);

        await UntilCopiedAsync(next);

        Assert.False((await ListedAsync(broken)).HasSmallCopy);
        Assert.False((await ListedAsync(huge)).HasSmallCopy);
        Assert.Equal(HttpStatusCode.NotFound, await SmallStatusAsync(_mona, broken));
        await UntilAsync(async () => (await CopyJobsAsync()).Count == 0);
    }

    [Fact]
    public async Task A_picture_the_library_fails_on_keeps_the_icon_and_is_not_tried_again()
    {
        FakeMaker maker = new(_ => throw new InvalidOperationException("The library failed."));
        await UseMakerAsync(maker);

        long id = await UploadAsync("hero.png", PICTURE);
        await UntilAsync(async () => (await CopyJobsAsync()).Count == 0);

        Assert.Equal(1, maker.Calls);
        Assert.False((await ListedAsync(id)).HasSmallCopy);
    }

    [Fact]
    public async Task A_copy_the_storage_did_not_take_is_tried_again()
    {
        long id = await UploadAsync("hero.png", PICTURE);
        _workspace.Server.Files.IsFailingSaves = true;
        await UntilAsync(async () => (await CopyJobsAsync()).Any(job => job.LastError is not null));
        Assert.False((await ListedAsync(id)).HasSmallCopy);

        _workspace.Server.Files.IsFailingSaves = false;

        await UntilCopiedAsync(id);
    }

    [Fact]
    public async Task A_storage_that_never_answers_for_a_picture_does_not_keep_the_next_one_waiting()
    {
        long silent = await UploadAsync("silent.png", PICTURE);
        _workspace.Server.Files.SilentKey = await KeyAsync(silent);
        long next = await UploadAsync("next.png", PICTURE);

        await UntilCopiedAsync(next);

        Assert.False((await ListedAsync(silent)).HasSmallCopy);
        Assert.Contains(await CopyJobsAsync(), job => job.LastError is not null);
    }

    [Fact]
    public async Task A_purged_picture_takes_its_small_copy_with_it()
    {
        long id = await UploadAsync("hero.png", PICTURE);
        await UntilCopiedAsync(id);

        await PurgeAsync(id);

        await _workspace.RunJobsUntilFilesKeptAsync(0);
    }

    [Fact]
    public async Task A_picture_purged_while_its_copy_is_made_leaves_nothing_behind()
    {
        using ManualResetEventSlim isMaking = new();
        using ManualResetEventSlim mayEnd = new();
        await UseMakerAsync(HeldMaker(isMaking, mayEnd));
        long id = await UploadAsync("hero.png", PICTURE);
        await UntilAsync(() => Task.FromResult(isMaking.IsSet));

        await PurgeAsync(id);
        await _workspace.RunJobsUntilFilesKeptAsync(0);
        mayEnd.Set();
        await UntilAsync(async () => (await CopyJobsAsync()).Count == 0);

        Assert.Empty(_workspace.Server.Files.Keys);
    }

    [Fact]
    public async Task An_attachment_copied_while_the_small_copy_is_made_shows_it_too()
    {
        long id = await UploadAsync("hero.png", PICTURE);
        await UntilCopiedAsync(id);
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            Attachment late = (await db.Attachments.AsNoTracking().SingleAsync(row => row.Id == id, Ct)).Copy();
            (late.TaskId, late.HasSmallCopy) = (_task, false);
            db.Attachments.Add(late);
            await db.SaveChangesAsync(Ct);
        }

        await UntilAsync(async () => (await _mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!.All(file => file.HasSmallCopy));

        Assert.Equal(2, _workspace.Server.Files.Keys.Count);
    }

    [Fact]
    public async Task A_picture_on_a_template_and_on_a_task_made_from_it_is_shown_on_both()
    {
        ITaskTemplateService templates = _workspace.Server.Api<ITaskTemplateService>(_mona.Browser);
        long template = await templates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = _project, Name = "Launch" }, Ct);
        long id = await Files(_mona).UploadAsync(new AttachmentPlace { TaskTemplateId = template }, ("hero.png", new ByteArrayContent(PICTURE)));
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Attachment made = (await db.Attachments.AsNoTracking().SingleAsync(row => row.Id == id, Ct)).Copy();
        made.TaskId = _task;
        db.Attachments.Add(made);
        await db.SaveChangesAsync(Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _task), signal.SignalAsync);
        await signal.DrainAsync();

        await UntilCopiedAsync(made.Id);

        await signal.WaitAsync();
        await UntilAsync(() => db.Attachments.AsNoTracking().Where(row => row.StorageKey == made.StorageKey).AllAsync(row => row.HasSmallCopy, Ct));
    }

    [Fact]
    public async Task A_key_resource_gets_one_too()
    {
        long id = await Files(_mona).UploadAsync(new AttachmentPlace { ProjectId = _project }, ("hero.png", new ByteArrayContent(PICTURE)));

        await UntilAsync(async () => await SmallStatusAsync(_mona, id) == HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.NotFound, await SmallStatusAsync(_omar, id));
    }

    /// <summary>A maker that says when it has begun by <paramref name="isMaking" /> and ends only once <paramref name="mayEnd" /> is set.</summary>
    private static FakeMaker HeldMaker(ManualResetEventSlim isMaking, ManualResetEventSlim mayEnd) => new(picture =>
    {
        isMaking.Set();
        Assert.True(mayEnd.Wait(TimeSpan.FromSeconds(30)));
        return picture;
    });

    private async Task SeedAsync(TestWorkspace workspace)
    {
        _workspace = workspace;
        long art = await _workspace.CreateTeamAsync("Art");
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Reorganisation", (art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    /// <summary>Starts over on a server with workers built with <paramref name="configure" />.</summary>
    private async Task UseAsync(Action<IWebHostBuilder> configure)
    {
        await _workspace.DisposeAsync();
        await SeedAsync(await TestWorkspace.StartIsolatedAsync(postgres, configure));
    }

    private Task UseMakerAsync(ISmallCopyMaker maker) => UseAsync(builder => builder.ConfigureTestServices(services => services.AddSingleton(maker)));

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_workspace, member);

    private Task<long> UploadAsync(string name, byte[] content) => Files(_mona).UploadAsync(new AttachmentPlace { TaskId = _task }, (name, new ByteArrayContent(content)));

    private Task<HttpResponseMessage> SmallAsync(TestWorkspace.Member member, long id) => Files(member).Client.GetAsync(AttachmentRoutes.SmallCopyPathOf(id), Ct);

    private async Task<HttpStatusCode> SmallStatusAsync(TestWorkspace.Member member, long id)
    {
        using HttpResponseMessage answer = await SmallAsync(member, id);
        return answer.StatusCode;
    }

    private async Task<AttachmentView> ListedAsync(long id) => (await _mona.Tasks.GetTaskAsync(_task, Ct)).Attachments!.Single(file => file.Id == id);

    private async Task<string> KeyAsync(long id)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return (await db.Attachments.Where(row => row.Id == id).Select(row => row.StorageKey).SingleAsync(Ct))!;
    }

    private async Task<List<Job>> CopyJobsAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Jobs.AsNoTracking().Where(job => job.Type == JobRunner<MakeSmallCopy>.Type).ToListAsync(Ct);
    }

    private async Task PurgeAsync(long id)
    {
        await Files(_mona).Service.RemoveAsync(id, Ct);
        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = id }, Ct);
    }

    private Task UntilCopiedAsync(long id) => UntilAsync(async () => (await ListedAsync(id)).HasSmallCopy);

    /// <summary>Lets the workers run until <paramref name="isReached" />.</summary>
    private async Task UntilAsync(Func<Task<bool>> isReached)
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            if (await isReached())
                return;

            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail("The small copies did not get there.");
    }

    /// <summary>Answers what <paramref name="make" /> does with a picture, and counts.</summary>
    private sealed class FakeMaker(Func<byte[], byte[]?> make) : ISmallCopyMaker
    {
        private int _calls;

        public int Calls => _calls;

        public byte[]? TryMake(byte[] picture, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return make(picture);
        }
    }
}
