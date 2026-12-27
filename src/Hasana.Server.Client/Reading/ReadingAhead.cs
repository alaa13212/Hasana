using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.RemoteService;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Reading;

/// <summary><see cref="IReadingAhead" /> whose answers <see cref="RecentAnswers" /> keeps.</summary>
public sealed class ReadingAhead(IPageReads pages, IPageCardReads cards, ITaskPaneService panes, IShownBefore before, IPageInView page, IConnection connection, NavigationManager navigation, TimeProvider clock) : IReadingAhead
{
    /// <summary>How many addresses that are only pointed at are read at once.</summary>
    public const int MOST_AT_ONCE = 2;

    /// <summary>How long the app is open before <see cref="BeginUsualAsync" /> reads, which leaves the first page alone.</summary>
    public static readonly TimeSpan USUAL_AFTER = TimeSpan.FromSeconds(4);

    /// <summary>How long after it was read ahead an answer needs no asking anew.</summary>
    private static readonly TimeSpan FRESHNESS = TimeSpan.FromSeconds(10);

    private static readonly string[] USUAL = [MyTasksPage.ROUTE, ProjectsPage.ROUTE, TeamsPage.ROUTE];

    /// <summary>The addresses being read, and whether it is the parts of the page there.</summary>
    private readonly HashSet<(string Address, bool IsOfCards)> _reading = [];

    public void Begin(string address, bool isPressed)
    {
        if (!isPressed && _reading.Count >= MOST_AT_ONCE)
            return;

        _ = ReadAsync(address);
        if (isPressed)
            _ = ReadAsync(address, isOfCards: true);
    }

    public async Task BeginUsualAsync()
    {
        await Task.Delay(USUAL_AFTER, clock);
        foreach (string address in USUAL)
            await ReadAsync(address);
    }

    /// <summary>The timestamp of <paramref name="clock" /> from which on an answer read ahead needs no asking anew.</summary>
    internal static long FreshSince(TimeProvider clock) => clock.GetTimestamp() - (long)(FRESHNESS.TotalSeconds * clock.TimestampFrequency);

    /// <summary>Reads what <paramref name="address" /> shows, or what the parts of its page do; a read that fails is left to the page.</summary>
    private async Task ReadAsync(string address, bool isOfCards = false)
    {
        if (connection.IsOffline || !_reading.Add((address, isOfCards)))
            return;

        try
        {
            OpenableAddress opened = OpenableAddress.From(address);
            await (isOfCards ? ReadCardsAsync(opened) : Task.WhenAll(ReadPageAsync(opened), ReadPaneAsync(opened)));
        }
        catch (Exception failure) when (failure is RefusedException or RemoteServiceException or OperationCanceledException)
        {
        }
        finally
        {
            _reading.Remove((address, isOfCards));
        }
    }

    private Task ReadPageAsync(OpenableAddress opened) => IsHere(opened) && OpenableAddress.From(navigation.PathAndQuery()).View == opened.View ? Task.CompletedTask : KeepAsync(() => pages.ReadAsync(opened));

    private Task ReadCardsAsync(OpenableAddress opened) => IsHere(opened) ? Task.CompletedTask : KeepAsync(() => cards.ReadAsync(opened));

    /// <summary>Reads what the pane of the task named by <paramref name="opened" /> shows, unless a pane showed that before.</summary>
    private Task ReadPaneAsync(OpenableAddress opened)
    {
        if (opened.TaskId is not { } taskId || taskId < 0 || before.Find<TaskDetail>(taskId) is not null)
            return Task.CompletedTask;

        long? projectId = IsHere(opened) ? page.ProjectOf(taskId) : opened.Root == ProjectLink.ROOT ? opened.Id : null;
        TaskPaneQuery query = new() { TaskId = taskId, OpenedFromProjectId = projectId };
        return KeepAsync(() => panes.GetPaneAsync(query, CancellationToken.None));
    }

    /// <summary>Whether <paramref name="opened" /> is on the page that is open.</summary>
    private bool IsHere(OpenableAddress opened) => opened.Path == $"/{navigation.PagePath()}";

    /// <summary>Has <see cref="RecentAnswers" /> keep what <paramref name="read" /> is answered with.</summary>
    private Task KeepAsync(Func<Task> read) => new RecentReading(clock.GetTimestamp()) { IsAhead = true }.RunAsync(async () =>
    {
        await read();
        return true;
    }, _ => { });
}
