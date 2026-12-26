using System.Net;
using System.Net.Mime;
using System.Text;
using Hasana.Application.Branding;
using Hasana.Application.Invites;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Goals;
using Hasana.Application.MyWork;
using Hasana.Application.PasswordResets;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.RemoteService;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Reading;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What a device can read without a connection.</summary>
public sealed class CopiedReadsTests
{
    private const long TASK_ID = 12;
    private const string MY_TASKS = "MyWorkService/GetMyTasks";
    private const string ASSIGNABLE = "TaskService/GetAssignable";
    private const string STATE = "SignInService/GetState";
    private const string GOALS = "GoalService/GetChoices";

    private static readonly HttpRequestException UNREACHABLE = new("Failed to fetch");

    private readonly FakeRemoteServer _server = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly StubBrowserCopies _browser = new();
    private readonly Connection _connection;
    private readonly DeviceCopies _copies;
    private CopiedReads _reads;

    public CopiedReadsTests()
    {
        _connection = new Connection(_clock);
        _copies = new DeviceCopies(_browser, _clock);
        _reads = new CopiedReads(_server, _connection, _copies, _clock);
        AnswerAs(1);
        _server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [new PersonSummary(5, "Huda Nasser", "huda@example.com")]);
    }

    [Fact]
    public async Task What_was_read_with_a_connection_is_read_again_without_one()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        Disconnect();

        IReadOnlyList<PersonSummary> read = await ReadAssignableAsync();

        Assert.Equal("Huda Nasser", Assert.Single(read).Name);
        Assert.True(_connection.IsOffline);
    }

    [Fact]
    public async Task A_copy_tells_how_old_it_is()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        DateTimeOffset copiedAt = _clock.GetUtcNow();
        _clock.Advance(TimeSpan.FromHours(2));
        Disconnect();

        CopyReading reading = CopyReading.Start();
        await ReadAssignableAsync();

        Assert.Equal(copiedAt, reading.CopiedAt);
    }

    [Fact]
    public async Task A_reopened_page_reads_what_the_last_one_stored()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        Disconnect();
        _reads = Open();

        Assert.Equal(1, (await ReadStateAsync()).Person!.Id);
        Assert.Single(await ReadAssignableAsync());
    }

    [Fact]
    public async Task What_was_never_read_and_what_is_not_stored_are_refused_for_want_of_a_connection()
    {
        await SignInAsync();
        Disconnect();

        await AssertNoConnectionAsync(ReadAssignableAsync);
        await AssertNoConnectionAsync(() => _reads.InvokeAsync<GoalChoices>(GOALS, [], TestContext.Current.CancellationToken));
        await AssertNoConnectionAsync(() => _reads.InvokeAsync("TaskService/RenameTask", [], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Copies_stop_being_readable_and_go_after_three_days_without_a_connection()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        Disconnect();
        _clock.Advance(TimeSpan.FromDays(3) - TimeSpan.FromMinutes(1));
        Assert.Single(await ReadAssignableAsync());

        _clock.Advance(TimeSpan.FromMinutes(1));

        await AssertNoConnectionAsync(ReadAssignableAsync);
        Assert.Empty(_browser.Texts);
        Assert.Empty(_browser.Answers);
    }

    [Fact]
    public async Task An_answer_to_anything_keeps_older_copies_for_three_more_days()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        _clock.Advance(TimeSpan.FromDays(2));
        await ReadStateAsync();
        _clock.Advance(TimeSpan.FromDays(2));
        Disconnect();

        Assert.Single(await ReadAssignableAsync());
    }

    [Fact]
    public async Task Somebody_elses_copies_go_as_soon_as_another_person_is_signed_in()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        AnswerAs(2);
        await ReadStateAsync();
        Disconnect();

        await AssertNoConnectionAsync(ReadAssignableAsync);
        Assert.Equal(2, (await ReadStateAsync()).Person!.Id);
    }

    [Fact]
    public async Task A_session_that_ended_takes_the_copies_with_it()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        AnswerAs(null);

        await ReadStateAsync();
        await ReadAssignableAsync();

        Assert.Empty(_browser.Texts);
        Assert.Empty(_browser.Answers);
    }

    [Fact]
    public async Task A_copy_goes_once_Hasana_refuses_what_it_shows()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        _server.Refuse<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), Refusal.UnknownTask);
        await Assert.ThrowsAsync<RefusedException>(ReadAssignableAsync);
        Disconnect();

        await AssertNoConnectionAsync(ReadAssignableAsync);
    }

    [Fact]
    public async Task A_copy_is_shown_when_Hasana_takes_long_and_the_connection_counts_as_lost_only_when_no_answer_comes()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        _server.Hold<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default));

        Task<IReadOnlyList<PersonSummary>> reading = ReadAssignableAsync();
        _clock.Advance(CopiedReads.PATIENCE);

        Assert.Single(await reading);
        Assert.False(_connection.IsOffline);
        _clock.Advance(CopiedReads.LOST_AFTER - CopiedReads.PATIENCE);
        await WaitUntilAsync(() => _connection.IsOffline);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_call_that_gives_up_long_after_loses_the_connection_only_when_nothing_was_answered_meanwhile(bool isAnsweredMeanwhile)
    {
        await SignInAsync();
        TaskCompletionSource<IReadOnlyList<PersonSummary>> held = _server.Hold<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default));
        Task<IReadOnlyList<PersonSummary>> reading = ReadAssignableAsync();
        _clock.Advance(TimeSpan.FromSeconds(1));
        if (isAnsweredMeanwhile)
            await ReadStateAsync();

        held.SetException(new TaskCanceledException());

        await AssertNoConnectionAsync(() => reading);
        Assert.Equal(!isAnsweredMeanwhile, _connection.IsOffline);
    }

    [Fact]
    public async Task A_database_that_never_answers_holds_up_no_answer_and_no_signing_out()
    {
        _browser.Answering = new TaskCompletionSource().Task;

        await SignInAsync();
        Assert.Single(await ReadAssignableAsync());
        Task leaving = _copies.ClearAsync();
        _clock.Advance(DeviceCopies.PATIENCE);

        await leaving.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_database_that_never_answers_leaves_a_read_without_a_connection_refused()
    {
        await SignInAsync();
        Disconnect();
        _browser.Answering = new TaskCompletionSource().Task;

        Task<IReadOnlyList<PersonSummary>> reading = ReadAssignableAsync();
        _clock.Advance(DeviceCopies.PATIENCE);

        await AssertNoConnectionAsync(() => reading.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_answer_that_arrives_after_signing_out_is_not_stored()
    {
        await SignInAsync();
        TaskCompletionSource<IReadOnlyList<PersonSummary>> held = _server.Hold<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default));
        Task<IReadOnlyList<PersonSummary>> reading = ReadAssignableAsync();

        await _copies.ClearAsync();
        await _copies.BelongToAsync(2);
        held.SetResult([]);
        await reading;

        Assert.Empty(await _browser.ListAsync());
    }

    [Fact]
    public async Task A_copy_still_being_stored_does_not_come_back_after_signing_out()
    {
        await SignInAsync();
        TaskCompletionSource answering = new();
        _browser.Answering = answering.Task;
        await ReadAssignableAsync();

        Task leaving = _copies.ClearAsync();
        answering.SetResult();
        await leaving;

        Assert.Empty(await _browser.ListAsync());
    }

    [Theory]
    [InlineData("{\"At\":\"2027-03-01T09:00:00+00:00\",\"Version\":\"older\"}")]
    [InlineData("{\"At\":\"2027-03-01T09:00:00+00:00\"}")]
    [InlineData("not JSON")]
    public async Task A_copy_of_another_version_or_that_cannot_be_read_counts_as_none(string label)
    {
        await SignInAsync();
        await ReadAssignableAsync();
        _browser.Labels[Assert.Single(await _browser.ListAsync(), key => key.StartsWith(ASSIGNABLE, StringComparison.Ordinal))] = label;
        Disconnect();

        await AssertNoConnectionAsync(ReadAssignableAsync);
    }

    [Fact]
    public async Task The_text_Hasana_sent_is_what_is_stored_and_read_again()
    {
        const string sent = """[{"id":5,"name":"هدى Nasser","email":"huda@example.com","isSentByALaterServer":true}]""";
        using HttpClient http = new(new FixedAnswer($$"""{"status":"Ok","result":{{sent}}}"""));
        http.BaseAddress = new Uri("https://hasana.example/");
        await _copies.BelongToAsync(1);
        _reads = new CopiedReads(new EarlyAnswers(new RemoteServiceInvoker(http, []), _clock), _connection, _copies, _clock);
        await ReadAssignableAsync();

        Assert.Equal(sent, Encoding.UTF8.GetString(Assert.Single(_browser.Answers).Value));
        Disconnect();
        _reads = Open();
        Assert.Equal("هدى Nasser", Assert.Single(await ReadAssignableAsync()).Name);
    }

    [Fact]
    public async Task A_copy_whose_answer_has_another_form_counts_as_none()
    {
        await SignInAsync();
        await _copies.KeepAsync(StoredRead.Find(ASSIGNABLE, [RemoteJson.ToElement(TASK_ID)])!, new StoredAnswer("{}"u8.ToArray()));
        Disconnect();

        await AssertNoConnectionAsync(ReadAssignableAsync);
    }

    [Fact]
    public async Task Asking_who_is_signed_in_finds_the_connection_again()
    {
        await SignInAsync();
        Disconnect();
        await ReadStateAsync();
        Assert.True(_connection.IsOffline);
        AnswerAs(1);

        await ReadStateAsync();

        Assert.False(_connection.IsOffline);
    }

    [Theory]
    [InlineData(502, true)]
    [InlineData(503, true)]
    [InlineData(500, false)]
    public async Task A_server_that_is_away_counts_as_no_connection_and_one_that_fails_does_not(int status, bool isOffline)
    {
        await SignInAsync();
        _server.Fault<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new RemoteServiceException("Away", status));

        await Assert.ThrowsAnyAsync<Exception>(() => _reads.InvokeAsync<MyTasks>(MY_TASKS, [], TestContext.Current.CancellationToken));

        Assert.Equal(isOffline, _connection.IsOffline);
    }

    [Fact]
    public async Task Copies_about_a_task_out_of_reach_can_be_removed()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        DeviceCopies copies = new(_browser, _clock);
        LiveItem task = new(LiveItemKind.Task, TASK_ID);
        Assert.Equal([task], await copies.ListItemsAsync());

        await copies.ForgetAboutAsync([task]);

        Assert.Empty(await copies.ListItemsAsync());
    }

    [Fact]
    public async Task Until_the_first_answer_all_reads_wait_only_once_before_their_copies_are_given()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        HoldAll();
        CopiedReads page = OpenAnew();
        CopyReading.Start();
        Task<SignInState> state = page.InvokeAsync<SignInState>(STATE, [], TestContext.Current.CancellationToken);
        _clock.Advance(CopiedReads.FIRST_PATIENCE - TimeSpan.FromMilliseconds(1));
        Assert.False(state.IsCompleted);

        _clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(1, (await state).Person!.Id);
        Assert.Single(await ReadAssignableAsync(page));
        Assert.Single(await ReadAssignableAsync(page));
    }

    [Fact]
    public async Task Once_Hasana_has_answered_a_slow_read_waits_long_before_its_copy_is_given()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        CopiedReads page = OpenAnew();
        await page.InvokeAsync<SignInState>(STATE, [], TestContext.Current.CancellationToken);
        HoldAll();

        Task<IReadOnlyList<PersonSummary>> reading = ReadAssignableAsync(page);
        _clock.Advance(CopiedReads.PATIENCE - TimeSpan.FromMilliseconds(1));
        Assert.False(reading.IsCompleted);
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Single(await reading);
    }

    [Fact]
    public async Task Who_is_signed_in_is_not_told_from_a_copy_early_to_whoever_takes_no_late_answer()
    {
        await SignInAsync();
        HoldAll();

        Task<SignInState> state = OpenAnew().InvokeAsync<SignInState>(STATE, [], TestContext.Current.CancellationToken);
        _clock.Advance(CopiedReads.FIRST_PATIENCE);
        Assert.False(state.IsCompleted);
        _clock.Advance(CopiedReads.PATIENCE - CopiedReads.FIRST_PATIENCE);

        Assert.Equal(1, (await state).Person!.Id);
    }

    [Theory]
    [InlineData("SignInService/SignIn")]
    [InlineData("SignInService/SignInWithAdminSignInLink")]
    [InlineData("SignInService/FinishProviderSignIn")]
    [InlineData("InviteService/Accept")]
    [InlineData("PasswordResetService/Reset")]
    public async Task Nobody_who_signs_in_is_shown_the_copies_of_the_person_before(string route)
    {
        await SignInAsync();
        await ReadAssignableAsync();
        AnswerSignIns();
        CopiedReads page = OpenAnew();

        await page.InvokeAsync(route, [], TestContext.Current.CancellationToken);

        Assert.Empty(_browser.Texts);
        Disconnect();
        await AssertNoConnectionAsync(() => ReadAssignableAsync(OpenAnew()));
    }

    [Fact]
    public async Task Branding_read_before_anybody_is_signed_in_is_stored_once_somebody_is()
    {
        _server.Answer<IOrganisationBrandingService, OrganisationBranding>(service => service.GetAsync(default), new OrganisationBranding { Name = "Al-Noor" });
        await ReadBrandingAsync();
        Assert.Empty(_browser.Texts);

        await SignInAsync();
        _server.Fault<IOrganisationBrandingService, OrganisationBranding>(service => service.GetAsync(default), UNREACHABLE);
        _reads = Open();

        Assert.Equal("Al-Noor", (await ReadBrandingAsync()).Name);
    }

    private static async Task WaitUntilAsync(Func<bool> isSo)
    {
        while (!isSo())
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, TestContext.Current.CancellationToken);
    }

    private static async Task AssertNoConnectionAsync(Func<Task> call) => Assert.Equal(Refusal.NoConnection, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    private CopiedReads Open() => new(_server, _connection, new DeviceCopies(_browser, _clock), _clock);

    /// <summary>The reads of a page opened anew, which Hasana has not answered yet.</summary>
    private CopiedReads OpenAnew() => new(_server, new Connection(_clock), new DeviceCopies(_browser, _clock), _clock);

    private void HoldAll()
    {
        _server.Hold<ISignInService, SignInState>(service => service.GetStateAsync(default));
        _server.Hold<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default));
    }

    private void AnswerSignIns()
    {
        _server.Answer<ISignInService>(service => service.SignInAsync(default!, default));
        _server.Answer<ISignInService>(service => service.SignInWithAdminSignInLinkAsync(default!, default));
        _server.Answer<ISignInService>(service => service.FinishProviderSignInAsync(default!, default));
        _server.Answer<IInviteService>(service => service.AcceptAsync(default!, default));
        _server.Answer<IPasswordResetService>(service => service.ResetAsync(default!, default));
    }

    private Task<OrganisationBranding> ReadBrandingAsync() => _reads.InvokeAsync<OrganisationBranding>("OrganisationBrandingService/Get", [], TestContext.Current.CancellationToken);

    private void AnswerAs(long? personId) =>
        _server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, personId is { } id ? new SignedInPerson(id, "Mona Al-Saud", false, true) : null, false));

    private void Disconnect()
    {
        _server.Fault<ISignInService, SignInState>(service => service.GetStateAsync(default), UNREACHABLE);
        _server.Fault<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), UNREACHABLE);
        _server.Fault<IGoalService, GoalChoices>(service => service.GetChoicesAsync(default), UNREACHABLE);
    }

    private Task SignInAsync() => ReadStateAsync();

    private Task<SignInState> ReadStateAsync() => _reads.InvokeAsync<SignInState>(STATE, [], TestContext.Current.CancellationToken);

    private Task<IReadOnlyList<PersonSummary>> ReadAssignableAsync() => ReadAssignableAsync(_reads);

    private static Task<IReadOnlyList<PersonSummary>> ReadAssignableAsync(CopiedReads reads) =>
        reads.InvokeAsync<IReadOnlyList<PersonSummary>>(ASSIGNABLE, [RemoteJson.ToElement(TASK_ID)], TestContext.Current.CancellationToken);

    /// <summary>Answers every request with <paramref name="json" />.</summary>
    private sealed class FixedAnswer(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json) });
    }
}
