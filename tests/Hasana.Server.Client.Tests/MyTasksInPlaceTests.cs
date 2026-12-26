using System.Text.RegularExpressions;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>My Tasks left open through random changes against My Tasks opened after them.</summary>
public sealed partial class MyTasksInPlaceTests
{
    private const int STEPS = 30;
    private const int MOST_CHANGES = 4;
    private const int TOLD_CHANGES = 12;

    /// <summary>What the random changes are drawn from, each in the list and on the board.</summary>
    public static readonly MatrixTheoryData<int, bool> SEEDS = new([1, 2, 3, 4, 5, 6], [false, true]);

    [Theory]
    [MemberData(nameof(SEEDS))]
    public async Task My_Tasks_left_open_show_what_a_page_opened_after_the_changes_shows(int seed, bool isBoard)
    {
        Random random = new(seed);
        RandomMyTasks mine = new RandomMyTasks(random).Start();
        await using Browser left = new(mine, isBoard);
        await using Browser afresh = new(mine, isBoard);
        left.Open();
        Queue<string> told = new();

        for (int step = 1; step <= STEPS; step++)
        {
            told.Enqueue(await left.ActAsync(random));
            foreach (int _ in Enumerable.Range(0, random.Next(MOST_CHANGES)))
                told.Enqueue(mine.Change());

            await left.ReadAgainAsync();
            string[] expected = await afresh.OpenAsOnAsync(left);
            string[] actual = left.Lines();
            int line = expected.Zip(actual).TakeWhile(pair => pair.First == pair.Second).Count();
            if (line < Math.Max(expected.Length, actual.Length))
                Assert.Fail($"Seed {seed}, board {isBoard}, step {step}, line {line}.\nAfresh: {expected.ElementAtOrDefault(line)}\nLeft open: {actual.ElementAtOrDefault(line)}\nLast changes:\n{string.Join('\n', told.TakeLast(TOLD_CHANGES))}");
        }
    }

    [GeneratedRegex(" blazor:[^=]+=\"[^\"]*\"")]
    private static partial Regex HandlerIds();

    /// <summary>A browser with My Tasks open in it.</summary>
    private sealed class Browser : LocalisedContextBase
    {
        private const long ME = 1;

        private readonly StubBrowserDocument _document = new();
        private readonly StubChangeFeed _feed = new();
        private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
        private readonly RandomMyTasks _mine;
        private IRenderedComponent<MyTasksPage> _page = null!;

        private NavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

        public Browser(RandomMyTasks mine, bool isBoard)
        {
            _mine = mine;
            ComponentFactories.AddStub<OpenTaskPane>();
            Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
            Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
            Services.AddSingleton<IBrowserDocument>(_document);
            Services.AddSingleton<IChangeFeed>(_feed);
            Services.AddSingleton<TimeProvider>(_clock);
            Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), mine.Read);
            Server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default), mine.ReadRights);
            Navigation.NavigateTo(isBoard ? $"{MyTasksPage.ROUTE}?view=board" : MyTasksPage.ROUTE);
        }

        public void Open() => _page = RenderSignedIn<MyTasksPage>(new SignedInPerson(ME, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));

        /// <summary>Opens My Tasks anew at the time, the address and the width of <paramref name="other" />, with the same menus of tasks open, and answers what they show.</summary>
        public async Task<string[]> OpenAsOnAsync(Browser other)
        {
            await DisposeComponentsAsync();
            _clock.SetUtcNow(other._clock.GetUtcNow());
            _document.IsPhone = other._document.IsPhone;
            Navigation.NavigateTo(other.Navigation.Uri);
            Open();
            foreach (string buttonId in other.OpenMenus())
                await _page.Find($"#{buttonId}").ClickAsync();

            return Lines();
        }

        /// <summary>Does one thing a person does on the page, or lets days pass, and says which.</summary>
        public async Task<string> ActAsync(Random random)
        {
            switch (random.Next(7))
            {
                case 0:
                    return await GoAsync("task", $"{_mine.OneId()}");
                case 1:
                    return await GoAsync("task", null);
                case 2:
                    return await GoAsync(SortAddress.QUERY, SortAddress.Write(random.Next(2) == 0 ? TaskSort.Position : TaskSort.DueDate, false));
                case 3:
                    return await GoAsync(FilterAddress.QUERY, random.Next(3) > 0 ? null : FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late)));
                case 4:
                    _clock.Advance(TimeSpan.FromDays(random.Next(1, 12)));
                    return $"it is {_clock.GetUtcNow():O}";
                case 5:
                    await _page.InvokeAsync(() => _document.ResizeAsync(random.Next(3) == 0));
                    return $"phone {_document.IsPhone}";
                default:
                    foreach (string buttonId in _page.FindAll("[id^=my-task-actions-][aria-expanded=false]").Select(button => button.Id!).ToList())
                        await _page.Find($"#{buttonId}").ClickAsync();

                    return "open the menu of every task";
            }
        }

        /// <summary>Has the page read My Tasks again, as a live update does.</summary>
        public Task ReadAgainAsync() => _page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.MyWork, ME)));

        /// <summary>The markup of the page, a line for each tag.</summary>
        public string[] Lines() => HandlerIds().Replace(_page.Markup, string.Empty).Replace("<", "\n<", StringComparison.Ordinal).Split('\n');

        private List<string> OpenMenus() => _page.FindAll("[id^=my-task-actions-][aria-expanded=true]").Select(button => button.Id!).ToList();

        private async Task<string> GoAsync(string query, string? value)
        {
            await _page.InvokeAsync(() => Navigation.NavigateTo(Navigation.GetUriWithQueryParameter(query, value)));
            return $"go to {Navigation.Uri}";
        }
    }
}
