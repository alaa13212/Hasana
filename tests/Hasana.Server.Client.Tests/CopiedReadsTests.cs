using Hasana.Application.LiveUpdates;
using Hasana.Application.Goals;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.RemoteService;
using Hasana.Server.Client.Offline;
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
    private CopiedReads _reads;

    public CopiedReadsTests()
    {
        _connection = new Connection(_clock);
        _reads = Open();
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
    public async Task A_copy_is_shown_when_Hasana_takes_too_long()
    {
        await SignInAsync();
        await ReadAssignableAsync();
        _server.Hold<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default));

        Task<IReadOnlyList<PersonSummary>> reading = ReadAssignableAsync();
        _clock.Advance(CopiedReads.PATIENCE);

        Assert.Single(await reading);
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

    private static async Task AssertNoConnectionAsync(Func<Task> call) => Assert.Equal(Refusal.NoConnection, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    private CopiedReads Open() => new(_server, _connection, new DeviceCopies(_browser, _clock), _clock);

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

    private Task<IReadOnlyList<PersonSummary>> ReadAssignableAsync() =>
        _reads.InvokeAsync<IReadOnlyList<PersonSummary>>(ASSIGNABLE, [RemoteJson.ToElement(TASK_ID)], TestContext.Current.CancellationToken);
}
