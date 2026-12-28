using System.Net;
using System.Text;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Hasana.Server.Apis.Tests;

/// <summary>The pictures people upload of themselves.</summary>
public sealed class PersonPictureTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>What the metadata of an uploaded photo says of where it was taken.</summary>
    private const string LOCATION = "24.7136N 46.6753E";

    /// <summary>A source after <see cref="PersonPictureSource.Upload" /> in the order of precedence.</summary>
    private const PersonPictureSource SECOND = PersonPictureSource.Provider;

    /// <summary>A source after <see cref="SECOND" /> in the order of precedence.</summary>
    private const PersonPictureSource THIRD = SECOND + 1;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (art, TeamRole.Lead));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task An_uploaded_picture_shows_to_everyone_as_square_copies_the_browser_keeps()
    {
        await UploadAsync(_mona, TestPictures.Png(800, 400));

        ShownPersonPicture shown = Assert.Single(await Pictures(_omar).GetPicturesAsync(Ct));
        Assert.Equal(_mona.Id, shown.PersonId);
        foreach ((PersonPictureSize size, int side) in new[] { (PersonPictureSize.Large, 256), (PersonPictureSize.Small, 96) })
        {
            using HttpResponseMessage answer = await ReadAsync(_omar, new PersonPictureCopy(shown.PictureId, size));
            Assert.Equal("image/webp", answer.Content.Headers.ContentType!.MediaType);
            Assert.Equal("nosniff", Assert.Single(answer.Headers.GetValues("X-Content-Type-Options")));
            Assert.True(answer.Headers.CacheControl!.Private);
            Assert.Equal(TimeSpan.FromDays(365), answer.Headers.CacheControl.MaxAge);
            using SKBitmap copy = SKBitmap.Decode(await answer.Content.ReadAsByteArrayAsync(Ct));
            Assert.Equal((side, side), (copy.Width, copy.Height));
        }

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await ReleaseAsync();
        Assert.Equal(2, _workspace.Server.Files.Keys.Count);
    }

    [Fact]
    public async Task The_copies_hold_the_middle_of_the_picture_and_white_where_it_is_see_through()
    {
        using SKBitmap wide = new(new SKImageInfo(600, 200));
        wide.Erase(SKColors.Transparent);
        using (SKCanvas canvas = new(wide))
        {
            using SKPaint red = new() { Color = SKColors.Red };
            using SKPaint blue = new() { Color = SKColors.Blue };
            canvas.DrawRect(0, 0, 200, 200, red);
            canvas.DrawRect(200, 0, 100, 200, blue);
        }

        using SKData file = wide.Encode(SKEncodedImageFormat.Png, 100);
        await UploadAsync(_mona, file.ToArray());

        using HttpResponseMessage answer = await ReadAsync(_mona, new PersonPictureCopy(await PictureIdAsync(_mona), PersonPictureSize.Large));
        using SKBitmap copy = SKBitmap.Decode(await answer.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(200, copy.Width);
        SKColor left = copy.GetPixel(20, 100);
        SKColor right = copy.GetPixel(180, 100);
        Assert.True(left is { Blue: > 200, Red: < 60 }, left.ToString());
        Assert.True(right is { Blue: > 240, Red: > 240, Green: > 240 }, right.ToString());
    }

    [Fact]
    public async Task The_copies_hold_nothing_of_what_the_file_says_beside_its_picture()
    {
        await UploadAsync(_mona, PhotoWithLocation());

        long id = await PictureIdAsync(_mona);
        foreach (PersonPictureSize size in Enum.GetValues<PersonPictureSize>())
        {
            using HttpResponseMessage answer = await ReadAsync(_mona, new PersonPictureCopy(id, size));
            string text = Encoding.Latin1.GetString(await answer.Content.ReadAsByteArrayAsync(Ct));
            Assert.DoesNotContain(LOCATION, text);
            Assert.DoesNotContain("EXIF", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_new_picture_takes_the_place_of_the_old_one_whose_files_go()
    {
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        long old = await PictureIdAsync(_mona);
        string[] oldFiles = _workspace.Server.Files.Keys.ToArray();
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(LiveItem.PersonPictures, signal.SignalAsync);
        await signal.DrainAsync();

        await UploadAsync(_mona, TestPictures.Png(400, 400));

        await signal.WaitAsync();
        Assert.NotEqual(old, await PictureIdAsync(_mona));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(_mona, old));
        await ReleaseAsync();
        Assert.Equal(2, _workspace.Server.Files.Keys.Count);
        Assert.Empty(_workspace.Server.Files.Keys.Intersect(oldFiles));
    }

    [Fact]
    public async Task Pictures_uploaded_at_the_same_time_leave_one()
    {
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => UploadAsync(_mona, TestPictures.Png(300, 300))));

        Assert.Single(await Pictures(_mona).GetPicturesAsync(Ct));
        await ReleaseAsync();
        Assert.Equal(2, _workspace.Server.Files.Keys.Count);
    }

    [Fact]
    public async Task Someone_who_removes_their_picture_shows_none_until_they_upload_another()
    {
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        long id = await PictureIdAsync(_mona);

        await Pictures(_mona).RemoveOwnAsync(Ct);

        Assert.Empty(await Pictures(_omar).GetPicturesAsync(Ct));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(_mona, id));
        await ReleaseAsync();
        Assert.Empty(_workspace.Server.Files.Keys);

        await UploadAsync(_mona, TestPictures.Png(300, 300));
        Assert.Single(await Pictures(_omar).GetPicturesAsync(Ct));
    }

    [Fact]
    public async Task Without_a_pick_the_picture_from_the_first_source_shows_whichever_arrives_first()
    {
        await KeepAsync(THIRD);
        Assert.Equal(THIRD, await ShownSourceAsync());

        await KeepAsync(SECOND);
        Assert.Equal(SECOND, await ShownSourceAsync());

        await KeepAsync(THIRD);
        Assert.Equal(SECOND, await ShownSourceAsync());
    }

    [Fact]
    public async Task An_upload_stays_shown_when_a_picture_arrives_from_another_source()
    {
        await KeepAsync(SECOND);
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        Assert.Equal(PersonPictureSource.Upload, await ShownSourceAsync());

        await KeepAsync(SECOND);
        Assert.Equal(PersonPictureSource.Upload, await ShownSourceAsync());
    }

    [Fact]
    public async Task After_a_removal_no_source_shows_until_the_person_picks_one_which_then_wins_over_the_first()
    {
        await KeepAsync(THIRD);
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        await Pictures(_mona).RemoveOwnAsync(Ct);
        await KeepAsync(SECOND);
        await KeepAsync(THIRD);
        Assert.Null(await ShownSourceAsync());

        await PickAsync(THIRD);
        Assert.Equal(THIRD, await ShownSourceAsync());

        await KeepAsync(THIRD);
        await KeepAsync(SECOND);
        Assert.Equal(THIRD, await ShownSourceAsync());

        await UploadAsync(_mona, TestPictures.Png(300, 300));
        Assert.Equal(PersonPictureSource.Upload, await ShownSourceAsync());
    }

    [Fact]
    public async Task A_source_without_a_picture_is_not_picked()
    {
        await KeepAsync(THIRD);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPersonPicture, () => PickAsync(SECOND));

        await KeepAsync(SECOND);
        Assert.Equal(SECOND, await ShownSourceAsync());
    }

    [Fact]
    public async Task Someone_is_offered_their_pictures_that_do_not_show()
    {
        Assert.Empty(await PickableAsync());
        await KeepAsync(SECOND);
        Assert.Empty(await PickableAsync());
        await KeepAsync(THIRD);
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        Assert.Equal([SECOND, THIRD], await PickableAsync());

        await PickAsync(THIRD);
        Assert.Equal([PersonPictureSource.Upload, SECOND], await PickableAsync());

        await Pictures(_mona).RemoveOwnAsync(Ct);
        Assert.Equal([SECOND, THIRD], await PickableAsync());
        Assert.Empty(await Pictures(_omar).GetPickableAsync(Ct));
    }

    [Fact]
    public async Task Only_its_person_reads_a_picture_that_does_not_show()
    {
        await KeepAsync(SECOND);
        await UploadAsync(_mona, TestPictures.Png(300, 300));

        long hidden = Assert.Single(await Pictures(_mona).GetPickableAsync(Ct)).PictureId;

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(_mona, hidden));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(_omar, hidden));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(_workspace.Admin, hidden));
    }

    [Fact]
    public async Task A_picked_picture_reaches_everyone_at_once()
    {
        await KeepAsync(SECOND);
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(LiveItem.PersonPictures, signal.SignalAsync);
        await signal.DrainAsync();

        await PickAsync(SECOND);

        await signal.WaitAsync();
        Assert.Equal(SECOND, await ShownSourceAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_picture_that_cannot_be_saved_leaves_the_old_one_and_no_files(bool isStorageFailing)
    {
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        long old = await PictureIdAsync(_mona);
        string[] oldFiles = _workspace.Server.Files.Keys.Order().ToArray();

        if (isStorageFailing)
        {
            _workspace.Server.Files.SavesLeft = 1;
            await Assert.ThrowsAnyAsync<Exception>(() => UploadAsync(_mona, TestPictures.Png(400, 400)));
        }
        else
        {
            using FailingWrites failing = FailingWrites.Of(_workspace.Server, "INSERT INTO person_pictures ");
            await Assert.ThrowsAnyAsync<Exception>(() => UploadAsync(_mona, TestPictures.Png(400, 400)));
        }

        Assert.Equal(isStorageFailing ? 3 : 4, _workspace.Server.Files.Keys.Count);
        Assert.Equal(old, await PictureIdAsync(_mona));
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await ReleaseAsync();
        Assert.Equal(oldFiles, _workspace.Server.Files.Keys.Order());
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(_mona, old));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_workspace_admin_removes_the_picture_of_anyone(bool isDeactivated)
    {
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        await UploadAsync(_omar, TestPictures.Png(300, 300));
        if (isDeactivated)
            await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_mona.Id, Ct);

        Assert.Equal(2, (await Pictures(_omar).GetPicturesAsync(Ct)).Count);
        await Pictures(_workspace.Admin).RemoveAsync(_mona.Id, Ct);

        Assert.Equal(_omar.Id, Assert.Single(await Pictures(_omar).GetPicturesAsync(Ct)).PersonId);
        await ReleaseAsync();
        Assert.Equal(2, _workspace.Server.Files.Keys.Count);
    }

    [Fact]
    public async Task Nobody_else_removes_the_picture_of_another()
    {
        await UploadAsync(_mona, TestPictures.Png(300, 300));

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Pictures(_omar).RemoveAsync(_mona.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => Pictures(_workspace.Admin).RemoveAsync(TestWorkspace.UNKNOWN_ID, Ct));

        Assert.Single(await Pictures(_mona).GetPicturesAsync(Ct));
    }

    [Fact]
    public async Task A_file_that_is_no_picture_an_SVG_or_too_large_is_refused_with_its_reason_and_not_kept()
    {
        await AssertRefusedAsync(Refusal.InvalidPersonPicture, "Not a picture"u8.ToArray());
        await AssertRefusedAsync(Refusal.InvalidPersonPicture, []);
        await AssertRefusedAsync(Refusal.InvalidPersonPicture, TestPictures.HUGE);
        await AssertRefusedAsync(Refusal.InvalidPersonPicture, TestPictures.Png(4097, 10));
        await AssertRefusedAsync(Refusal.InvalidPersonPicture, TestPictures.Png(10, 4097));
        await AssertRefusedAsync(Refusal.InvalidPersonPicture, TestPictures.Png(300, 300)[..60]);
        await AssertRefusedAsync(Refusal.SvgPersonPicture, """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"/>"""u8.ToArray());
        await AssertRefusedAsync(Refusal.PersonPictureTooLarge, new byte[PersonPictureForm.SIZE_LIMIT + 1]);

        Assert.Empty(_workspace.Server.Files.Keys);
    }

    [Fact]
    public async Task Someone_not_signed_in_reads_no_picture_and_no_list_of_them()
    {
        await UploadAsync(_mona, TestPictures.Png(300, 300));
        long id = await PictureIdAsync(_mona);
        using HttpClient visitor = _workspace.Server.CreateClient();

        using HttpResponseMessage answer = await visitor.GetAsync(PersonPictureRoutes.PathOf(id, PersonPictureSize.Large), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        await Assert.ThrowsAnyAsync<Exception>(() => _workspace.Server.Api<IPersonPictureService>().GetPicturesAsync(Ct));
    }

    /// <summary>A JPEG whose metadata holds <see cref="LOCATION" />.</summary>
    private static byte[] PhotoWithLocation()
    {
        using SKBitmap picture = new(new SKImageInfo(300, 300));
        picture.Erase(SKColors.Green);
        using SKData file = picture.Encode(SKEncodedImageFormat.Jpeg, 90);
        byte[] jpeg = file.ToArray();
        byte[] metadata = [.. "Exif\0\0"u8, .. Encoding.ASCII.GetBytes(LOCATION)];
        int length = metadata.Length + 2;
        return [.. jpeg[..2], 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. metadata, .. jpeg[2..]];
    }

    private IPersonPictureService Pictures(TestWorkspace.Member member) => _workspace.Server.Api<IPersonPictureService>(member.Browser);

    private Task UploadAsync(TestWorkspace.Member member, byte[] file) => Pictures(member).UploadAsync(new PersonPictureForm { Content = file }, Ct);

    private Task AssertRefusedAsync(Refusal expected, byte[] file) => TestWorkspace.AssertRefusedAsync(expected, () => UploadAsync(_mona, file));

    private async Task<long> PictureIdAsync(TestWorkspace.Member member) => (await Pictures(member).GetPicturesAsync(Ct)).Single(picture => picture.PersonId == member.Id).PictureId;

    private async Task<HttpResponseMessage> ReadAsync(TestWorkspace.Member member, PersonPictureCopy copy)
    {
        using HttpClient client = _workspace.Server.CreateDefaultClient(new CookieContainerHandler(member.Browser));
        return await client.GetAsync(PersonPictureRoutes.PathOf(copy.Id, copy.Size), Ct);
    }

    private async Task<HttpStatusCode> StatusAsync(TestWorkspace.Member member, long pictureId)
    {
        using HttpResponseMessage answer = await ReadAsync(member, new PersonPictureCopy(pictureId, PersonPictureSize.Large));
        return answer.StatusCode;
    }

    /// <summary>Gives Mona a picture from <paramref name="source" />.</summary>
    private async Task KeepAsync(PersonPictureSource source)
    {
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPersonPictures>().KeepAsync(new NewPersonPicture(_mona.Id, source, TestPictures.Png(300, 300)), Ct);
    }

    /// <summary>Has Mona pick the picture from <paramref name="source" />.</summary>
    private Task PickAsync(PersonPictureSource source) => Pictures(_mona).PickAsync(source, Ct);

    private async Task<PersonPictureSource[]> PickableAsync() => (await Pictures(_mona).GetPickableAsync(Ct)).Select(pickable => pickable.Source).ToArray();

    /// <summary>The source of the picture everyone sees of Mona; null while they see none.</summary>
    private async Task<PersonPictureSource?> ShownSourceAsync()
    {
        IReadOnlyList<ShownPersonPicture> shown = await Pictures(_omar).GetPicturesAsync(Ct);
        if (shown.Count == 0)
            return null;

        long id = Assert.Single(shown).PictureId;
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(_omar, id));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return (await db.PersonPictures.SingleAsync(picture => picture.Id == id, Ct)).Source;
    }

    /// <summary>Runs every job that is due to drop files no picture holds.</summary>
    private async Task ReleaseAsync()
    {
        using DueJobs jobs = new(_workspace.Server, JobRunner<ReleasePersonPicture>.Type);
        while (await jobs.TryRunNextAsync())
        {
        }
    }
}
