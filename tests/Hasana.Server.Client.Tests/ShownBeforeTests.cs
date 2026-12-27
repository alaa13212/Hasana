using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What a screen left behind for the next one that shows the same.</summary>
public sealed class ShownBeforeTests
{
    private const string LIST = "list";
    private const string BOARD = "board";
    private const long RIG = 11;

    private readonly FakeTimeProvider _clock = new();
    private readonly IShownBefore _before;

    public ShownBeforeTests() =>
        _before = new ServiceCollection().AddSingleton<TimeProvider>(_clock).AddServerClient().BuildServiceProvider().GetRequiredService<IShownBefore>();

    [Fact]
    public async Task What_was_read_under_a_key_shows_again_until_it_is_too_old()
    {
        await OpenAsync(LIST);

        ShownWithChanges<TaskRow[]> again = Screen();
        Assert.True(again.Resume(_before, LIST));
        Assert.Equal("Rig", NameOn(again));
        Assert.False(Screen().Resume(_before, BOARD));

        _clock.Advance(TimeSpan.FromMinutes(11));

        Assert.False(Screen().Resume(_before, LIST));
    }

    [Fact]
    public async Task A_change_on_its_way_shows_on_the_next_screen_and_goes_there_when_it_is_refused()
    {
        ShownWithChanges<TaskRow[]> first = await OpenAsync(LIST);
        TaskCompletionSource sending = new();
        Task renaming = first.MakeRowAsync(Renamed("Rig the cape"), () => sending.Task);
        ShownWithChanges<TaskRow[]> next = Screen();
        next.Resume(_before, LIST);
        Assert.Equal("Rig the cape", NameOn(next));

        sending.SetException(new InvalidOperationException());

        await Assert.ThrowsAsync<InvalidOperationException>(() => renaming);
        Assert.Equal("Rig", NameOn(next));
    }

    [Fact]
    public async Task A_change_of_a_row_reaches_everything_kept_that_shows_the_task()
    {
        await OpenAsync(BOARD);
        ShownWithChanges<TaskRow[]> list = await OpenAsync(LIST);

        await list.MakeRowAsync(Renamed("Rig the cape"), () => Task.CompletedTask);

        ShownWithChanges<TaskRow[]> board = Screen();
        board.Resume(_before, BOARD);
        Assert.Equal("Rig the cape", NameOn(board));
    }

    [Fact]
    public async Task Another_change_has_what_shows_the_same_kind_read_anew()
    {
        await OpenAsync(BOARD);
        ShownWithChanges<TaskRow[]> list = await OpenAsync(LIST);

        await list.MakeAsync(_ => [], () => Task.CompletedTask);

        Assert.False(Screen().Resume(_before, BOARD));
        Assert.True(Screen().Resume(_before, LIST));
    }

    [Fact]
    public async Task The_row_of_a_task_is_found_in_whatever_showed_it()
    {
        Assert.Null(_before.FindRow(RIG));
        ShownWithChanges<TaskRow[]> list = await OpenAsync(LIST);
        await list.MakeRowAsync(Renamed("Rig the cape"), () => Task.CompletedTask);

        Assert.Equal("Rig the cape", _before.FindRow(RIG)?.Name);
        Assert.Null(_before.FindRow(12));
    }

    [Fact]
    public async Task What_may_no_longer_be_read_is_not_shown_again()
    {
        ShownWithChanges<TaskRow[]> list = await OpenAsync(LIST);

        await Assert.ThrowsAsync<RefusedException>(() => list.ReadAsync(() => throw new RefusedException(Refusal.UnknownProject)));

        Assert.False(Screen().Resume(_before, LIST));
    }

    private static RowChange Renamed(string name) => new(RIG, row => row with { Name = name });

    private static string NameOn(ShownWithChanges<TaskRow[]> screen) => Assert.Single(screen.Shown!).Name;

    private static ShownWithChanges<TaskRow[]> Screen() =>
        new(() => { }) { WithRow = (rows, change) => rows.Select(row => row.Id == change.TaskId ? change.Make(row) : row).ToArray() };

    /// <summary>Has a screen read one task and keep it under <paramref name="key" />.</summary>
    private async Task<ShownWithChanges<TaskRow[]>> OpenAsync(string key)
    {
        ShownWithChanges<TaskRow[]> screen = Screen();
        screen.Resume(_before, key);
        await screen.ReadAsync(() => Task.FromResult<TaskRow[]>([new TaskRow(RIG, "Rig", WorkStatus.ToDo, 0)]));
        return screen;
    }
}
