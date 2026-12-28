using System.Net;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Domain.Jobs;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The pictures people have at the sign-in provider.</summary>
public sealed class ProviderPictureTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string ADDRESS = "https://pictures.example/sara?size=96";
    private const string MOVED = "https://files.example/sara";

    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani", Picture: ADDRESS);
    private static readonly ProviderAccount SARA_WITHOUT = SARA with { Picture = null };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CookieContainer _sara = new();
    private TestWorkspace _workspace = null!;

    private FakePictureHost Host => _workspace.Server.ProviderPictures;

    private IPersonPictureService Pictures => _workspace.Server.Api<IPersonPictureService>(_sara);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        await SignInProviderTests.ConnectAsync(_workspace.Server, _workspace.Admin.Browser);
        Host.Put(ADDRESS, TestPictures.Png(200, 200));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Someone_without_an_upload_shows_the_picture_their_sign_in_names()
    {
        await SignInAsync(SARA);

        ShownPersonPicture shown = Assert.Single(await _workspace.Server.Api<IPersonPictureService>(_workspace.Admin.Browser).GetPicturesAsync(Ct));
        Assert.Equal((await _workspace.Server.Api<ISignInService>(_sara).GetStateAsync(Ct)).Person!.Id, shown.PersonId);
        Assert.Equal([ADDRESS], Host.Asked);
    }

    [Fact]
    public async Task A_picture_only_the_user_info_names_shows_too()
    {
        _workspace.Server.Provider.UserInfo = new { sub = SARA.Subject, picture = ADDRESS };

        await SignInAsync(SARA_WITHOUT, () => AssertNoAccessTokenKeptAsync());

        Assert.Single(await Pictures.GetPicturesAsync(Ct));
    }

    [Fact]
    public async Task User_info_of_another_account_or_without_a_picture_gives_none()
    {
        foreach (object said in new object[] { new { sub = "someone-else", picture = ADDRESS }, new { sub = SARA.Subject }, "no object" })
        {
            _workspace.Server.Provider.UserInfo = said;
            await SignInAsync(SARA_WITHOUT);
        }

        Assert.Empty(await Pictures.GetPicturesAsync(Ct));
        Assert.Empty(Host.Asked);
    }

    [Fact]
    public async Task An_uploaded_picture_stays_when_the_provider_sends_one()
    {
        await SignInAsync(SARA_WITHOUT);
        await Pictures.UploadAsync(new PersonPictureForm { Content = TestPictures.Png(300, 300) }, Ct);
        long uploaded = await ShownAsync();

        await SignInAsync(SARA);

        Assert.Equal(uploaded, await ShownAsync());
        PickablePersonPicture hidden = Assert.Single(await Pictures.GetPickableAsync(Ct));
        Assert.Equal(PersonPictureSource.Provider, hidden.Source);

        await SignInAsync(SARA);
        Assert.Equal(hidden, Assert.Single(await Pictures.GetPickableAsync(Ct)));
    }

    [Fact]
    public async Task Only_a_changed_picture_takes_the_place_of_the_one_before()
    {
        await SignInAsync(SARA);
        long first = await ShownAsync();

        await SignInAsync(SARA);
        Assert.Equal(first, await ShownAsync());

        Host.Put(ADDRESS, TestPictures.Png(100, 100));
        await SignInAsync(SARA);
        Assert.NotEqual(first, await ShownAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_removed_picture_stays_away_until_its_person_picks_it(bool isRemovedByAdmin)
    {
        await SignInAsync(SARA);
        ShownPersonPicture shown = Assert.Single(await Pictures.GetPicturesAsync(Ct));
        if (isRemovedByAdmin)
            await _workspace.Server.Api<IPersonPictureService>(_workspace.Admin.Browser).RemoveAsync(shown.PersonId, Ct);
        else
            await Pictures.RemoveOwnAsync(Ct);

        Host.Put(ADDRESS, TestPictures.Png(100, 100));
        await SignInAsync(SARA);
        Assert.Empty(await Pictures.GetPicturesAsync(Ct));

        await Pictures.PickAsync(PersonPictureSource.Provider, Ct);
        Assert.NotEqual(shown.PictureId, await ShownAsync());
    }

    [Fact]
    public async Task A_picture_that_cannot_be_had_leaves_the_sign_in_and_the_picture_before()
    {
        await SignInAsync(SARA);
        long first = await ShownAsync();

        Host.Answers[ADDRESS] = _ => throw new HttpRequestException("Nobody is there.");
        await SignInAsync(SARA);
        Host.Answers[ADDRESS] = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        await SignInAsync(SARA);
        Host.Answers[ADDRESS] = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("//", UriKind.Relative) } });
        await SignInAsync(SARA);
        Host.Put(ADDRESS, "Not a picture"u8.ToArray());
        await SignInAsync(SARA);
        Host.Put(ADDRESS, new byte[PersonPictureForm.SIZE_LIMIT + 1]);
        await SignInAsync(SARA);

        Assert.Equal(first, await ShownAsync());
    }

    [Fact]
    public async Task A_picture_that_cannot_be_stored_waits_for_the_next_sign_in_and_keeps_no_access_token()
    {
        _workspace.Server.Provider.UserInfo = new { sub = SARA.Subject, picture = ADDRESS };
        _workspace.Server.Files.SavesLeft = 0;
        await SignInAsync(SARA_WITHOUT);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.Jobs.AnyAsync(job => job.Type == JobRunner<KeepProviderPicture>.Type, Ct));
        Assert.Empty(await Pictures.GetPicturesAsync(Ct));
    }

    [Fact]
    public async Task A_picture_that_does_not_arrive_in_time_is_given_up()
    {
        TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Host.Answers[ADDRESS] = async token =>
        {
            asked.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, token);
            throw new InvalidOperationException();
        };
        Assert.NotNull(await _workspace.Server.SignInThroughProviderAsync(_sara, SARA));

        Task fetching = FetchAsync();
        await asked.Task.WaitAsync(Ct);
        _workspace.Server.Clock.Advance(KeepProviderPictureHandler.TIMEOUT);
        await fetching;

        Assert.Empty(await Pictures.GetPicturesAsync(Ct));
    }

    [Theory]
    [InlineData("http://pictures.example/sara")]
    [InlineData("https://127.0.0.1/sara")]
    [InlineData("https://10.0.0.8/sara")]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://[fd00::1]/sara")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("not an address")]
    public async Task An_address_that_is_not_a_public_https_one_is_never_asked(string address)
    {
        await SignInAsync(SARA with { Picture = address });
        Assert.Empty(Host.Asked);

        if (Uri.TryCreate(address, UriKind.Absolute, out _))
        {
            Host.Move(ADDRESS, address);
            await SignInAsync(SARA);
            Assert.Equal([ADDRESS], Host.Asked);
        }

        Assert.Empty(await Pictures.GetPicturesAsync(Ct));
    }

    [Fact]
    public async Task A_redirect_to_a_public_address_is_followed_but_not_for_ever()
    {
        Host.Put(MOVED, TestPictures.Png(200, 200));
        Host.Move(ADDRESS, MOVED);
        await SignInAsync(SARA);
        long first = await ShownAsync();
        Host.Asked.Clear();

        Host.Move(MOVED, ADDRESS);
        await SignInAsync(SARA);

        Assert.Equal(first, await ShownAsync());
        Assert.Equal(HostResolverExtensions.MAX_REDIRECTS + 1, Host.Asked.Count);
    }

    /// <summary>Signs Sara in as <paramref name="account" />, then fetches the picture it leads to.</summary>
    private async Task SignInAsync(ProviderAccount account, Func<Task>? beforeFetching = null)
    {
        Assert.NotNull(await _workspace.Server.SignInThroughProviderAsync(_sara, account));
        if (beforeFetching is not null)
            await beforeFetching();

        await FetchAsync();
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Empty(await db.Jobs.Where(job => job.Type == JobRunner<KeepProviderPicture>.Type).Select(job => job.LastError).ToListAsync(Ct));
    }

    private async Task FetchAsync()
    {
        using DueJobs jobs = new(_workspace.Server, JobRunner<KeepProviderPicture>.Type);
        while (await jobs.TryRunNextAsync())
        {
        }
    }

    private async Task AssertNoAccessTokenKeptAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        foreach (Job job in await db.Jobs.AsNoTracking().Where(job => job.Type == JobRunner<KeepProviderPicture>.Type).ToListAsync(Ct))
            Assert.DoesNotContain(FakeSignInProvider.ACCESS_TOKEN, job.Payload);
    }

    /// <summary>The id of the picture everyone sees of Sara.</summary>
    private async Task<long> ShownAsync() => Assert.Single(await Pictures.GetPicturesAsync(Ct)).PictureId;
}
