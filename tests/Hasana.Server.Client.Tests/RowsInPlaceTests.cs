using System.Text.RegularExpressions;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Selecting;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>A List or Board that stays open through random changes against one opened after them.</summary>
public sealed partial class RowsInPlaceTests
{
    private const int STEPS = 25;
    private const int MOST_CHANGES_AT_ONCE = 4;

    /// <summary>What the random changes are drawn from, each in the List and on the Board.</summary>
    public static readonly MatrixTheoryData<int, bool> SEEDS = new([1, 2, 3, 4, 5], [false, true]);

    [Theory]
    [MemberData(nameof(SEEDS))]
    public async Task Rows_kept_through_random_changes_read_as_on_a_page_opened_after_them(int seed, bool isBoard)
    {
        Random random = new(seed);
        RandomProject project = new RandomProject(random).Start();
        await using OpenPage kept = new(project, isBoard);
        await using OpenPage opened = new(project, isBoard);
        List<string> done = [];
        kept.Open(null);

        for (int step = 0; step < STEPS; step++)
        {
            for (int left = random.Next(MOST_CHANGES_AT_ONCE); left > 0; left--)
                done.Add($"{step}: {project.Change()}");

            done.Add($"{step}: {await kept.ActAsync(random)}");
            await kept.ReadAgainAsync();
            string expected = await opened.OpenLikeAsync(kept);

            string actual = kept.Rows();
            Assert.True(expected == actual, $"Seed {seed}, board {isBoard}, step {step}.\n{Difference(expected, actual)}\n{string.Join('\n', done.TakeLast(12))}");
        }
    }

    /// <summary>The two texts from shortly before the first place they differ in.</summary>
    private static string Difference(string expected, string actual)
    {
        const int before = 200;
        const int shown = 500;
        int start = Math.Max(0, expected.Zip(actual).TakeWhile(pair => pair.First == pair.Second).Count() - before);
        return $"Opened after: {expected[start..Math.Min(expected.Length, start + shown)]}\nKept: {actual[start..Math.Min(actual.Length, start + shown)]}";
    }

    [GeneratedRegex(" blazor:[^=]+=\"[^\"]*\"")]
    private static partial Regex HandlerIds();

    /// <summary>The pane of a task without anything in it.</summary>
    private sealed class BlankPane : TaskPane
    {
        public override Task SetParametersAsync(ParameterView parameters)
        {
            parameters.SetParameterProperties(this);
            return Task.CompletedTask;
        }

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>A browser with the page of a project, and what the person has opened on it.</summary>
    private sealed class OpenPage : ProjectPageContextBase
    {
        private readonly StubChangeFeed _feed = new();
        private readonly HashSet<long> _expanded = [];
        private readonly RandomProject _project;
        private readonly bool _isBoard;
        private IRenderedComponent<ProjectPage> _page = null!;
        private long? _openTaskId;

        private FakeTimeProvider Clock => (FakeTimeProvider)Services.GetRequiredService<TimeProvider>();

        private string RowPrefix => _isBoard ? "board-task-" : "task-";

        public OpenPage(RandomProject project, bool isBoard)
        {
            _project = project;
            _isBoard = isBoard;
            ComponentFactories.AddStub<ProjectFields>();
            ComponentFactories.Add<TaskPane, BlankPane>();
            Services.AddSingleton<IChangeFeed>(_feed);
            Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), project.Read);
            Server.Answer<IProjectService, FoldSectionForm>(service => service.FoldSectionAsync(default!, default), project.Fold);
            Server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default), project.ReadRights);
            Server.Answer<ITaskService, long, TaskDetail>(service => service.GetTaskAsync(0, default), project.ReadTask);
        }

        /// <summary>Opens the page with the pane of the task with <paramref name="taskId" />; null for none.</summary>
        public void Open(long? taskId)
        {
            NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
            navigation.NavigateTo(_isBoard ? ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH) : ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));
            if (taskId is not null)
                navigation.NavigateTo(navigation.GetUriWithQueryParameter(ProjectLink.TASK_QUERY, taskId));

            _page = Show();
        }

        /// <summary>Opens the page anew at the same time and with the same task, subtasks and date picker open as on <paramref name="other" />, and answers its rows.</summary>
        public async Task<string> OpenLikeAsync(OpenPage other)
        {
            await DisposeComponentsAsync();
            Clock.SetUtcNow(other.Clock.GetUtcNow());
            Open(other._openTaskId);
            await DrawAllAsync();
            foreach (long taskId in other._expanded.Where(_project.HasSubtasks).Where(_ => !_isBoard))
                await _page.Find($"#task-expand-{taskId}").ClickAsync();

            if (other.PickerId() is { } picker)
                await _page.Find($"#{picker}").ClickAsync();

            return Rows();
        }

        /// <summary>Does one thing a person does on the page, or lets days pass, and says which.</summary>
        public async Task<string> ActAsync(Random random)
        {
            await ReadAgainAsync();
            long taskId = _project.TaskIds[random.Next(_project.TaskIds.Count)];
            switch (random.Next(7))
            {
                case 0:
                    _openTaskId = taskId;
                    await _page.Find($"#{RowPrefix}{taskId}").ClickAsync();
                    return $"open {taskId}";
                case 1 when !_isBoard && _project.HasSubtasks(taskId):
                    if (!_expanded.Remove(taskId))
                        _expanded.Add(taskId);

                    await _page.Find($"#task-expand-{taskId}").ClickAsync();
                    return $"unfold or fold the subtasks of {taskId}";
                case 2 when _expanded.FirstOrDefault(_project.HasSubtasks) is > 0 and var parent:
                    _openTaskId = parent * RandomProject.SUBTASK_FACTOR;
                    await _page.Find($"#task-{_openTaskId}").ClickAsync();
                    return $"open {_openTaskId}";
                case 3 when !_isBoard:
                    await _page.Find($"#section-fold-{RandomProject.FOLDED_SECTION}").ClickAsync();
                    return "fold or unfold a section";
                case 4 when !_isBoard:
                    return await TurnPickerAsync(taskId);
                case 5:
                    int days = random.Next(1, 12);
                    Clock.Advance(TimeSpan.FromDays(days));
                    return $"{days} days pass";
                default:
                    await _page.InvokeAsync(() => Services.GetRequiredService<ISelection>().Toggle(new RowPick($"{RowPrefix}{taskId}", null)));
                    return $"select {taskId}";
            }
        }

        /// <summary>Has the page read its project again, as a live update does.</summary>
        public async Task ReadAgainAsync()
        {
            await _page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
            await DrawAllAsync();
        }

        /// <summary>The markup of the List or Board but for what an open date picker holds, which stays as the person left it.</summary>
        public string Rows()
        {
            AngleSharp.Dom.IElement rows = (AngleSharp.Dom.IElement)_page.Find(_isBoard ? "#board" : "#task-list").Clone();
            foreach (AngleSharp.Dom.IElement menu in rows.QuerySelectorAll(".date-menu"))
                menu.InnerHtml = string.Empty;

            return HandlerIds().Replace(rows.OuterHtml, string.Empty);
        }

        /// <summary>Has every row drawn, those folded away too.</summary>
        private Task DrawAllAsync() => ((StubBrowserElements)Services.GetRequiredService<IBrowserElements>()).NearAllAsync();

        private string? PickerId() => _page.FindAll("[id^='due-of-'][aria-expanded='true']").SingleOrDefault()?.Id;

        /// <summary>Closes the date picker that is open, or opens the one of the task with <paramref name="taskId" /> where the person may.</summary>
        private async Task<string> TurnPickerAsync(long taskId)
        {
            if (PickerId() is { } open)
            {
                await _page.Find(".date-menu").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
                return $"close {open}";
            }

            if (_page.FindAll($"#due-of-{taskId}").SingleOrDefault() is not { } picker)
                return $"no date picker on {taskId}";

            await picker.ClickAsync();
            return $"open the date picker of {taskId}";
        }
    }
}
