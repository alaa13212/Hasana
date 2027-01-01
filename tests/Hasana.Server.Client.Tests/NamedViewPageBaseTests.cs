using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class NamedViewPageBaseTests : LocalisedContextBase
{
    private const long PROJECT = 1;
    private const long OTHER = 2;
    private const long LATE_VIEW = 7;
    private const long DUE_VIEW = 8;

    private static readonly FilterGroup LATE = ReadyFilters.Of(ReadyFilter.Late);
    private static readonly string LATE_TEXT = FilterAddress.Write(LATE)!;
    private static readonly SavedViewSummary LATE_SUMMARY = new(LATE_VIEW, "Late", false, new SavedViewSettings { Where = LATE });
    private static readonly SavedViewSummary DUE_SUMMARY = new(DUE_VIEW, "Due", false, new SavedViewSettings { Sort = TaskSort.DueDate });

    private readonly List<ProbeLoad> _loads = [];
    private readonly Dictionary<long, TaskCompletionSource<string>> _heldLoads = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public NamedViewPageBaseTests()
    {
        Serve(null);
        Server.Answer<ISavedViewService, ViewReference, FoundView>(service => service.GetViewAsync(default!, default), reference => new FoundView(reference.ViewId switch
        {
            LATE_VIEW => LATE_SUMMARY,
            DUE_VIEW => DUE_SUMMARY,
            _ => null,
        }));
    }

    [Fact]
    public void The_address_written_after_the_default_is_shown_loads_nothing_more()
    {
        Serve(new SavedViewSettings { Where = LATE, Sort = TaskSort.DueDate });

        Show();

        Assert.Contains("filter=", Navigation.Uri);
        Assert.Contains("sort=DueDate", Navigation.Uri);
        Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.DueDate, null)], _loads);
    }

    [Fact]
    public void A_page_that_does_not_sort_by_fields_takes_no_field_from_its_address()
    {
        Navigation.NavigateTo("?sort=12");

        Show();

        Assert.Equal([new ProbeLoad(PROJECT, null, TaskSort.Position, null)], _loads);
    }

    [Fact]
    public void The_address_written_after_a_view_is_shown_loads_nothing_more()
    {
        Show();
        _loads.Clear();

        Navigation.NavigateTo($"?named={LATE_VIEW}");

        Assert.Contains("filter=", Navigation.Uri);
        Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.Position, null)], _loads);
    }

    [Fact]
    public void Each_change_of_what_the_page_asks_by_loads_once_and_any_other_change_loads_nothing()
    {
        IRenderedComponent<NamedViewProbePage> page = Show();
        _loads.Clear();

        Navigation.NavigateTo($"?filter={Uri.EscapeDataString(LATE_TEXT)}");
        Navigation.NavigateTo($"?filter={Uri.EscapeDataString(LATE_TEXT)}&sort=DueDate");
        page.Render(parameters => parameters.Add(probe => probe.Extra, "timeline"));
        Assert.Equal("timeline", _loads[^1].Extra);
        page.Render(parameters => parameters.Add(probe => probe.Pane, "task 5"));
        Navigation.NavigateTo($"?filter={Uri.EscapeDataString(LATE_TEXT)}&sort=DueDate&task=5");

        Assert.Equal(
        [
            new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.Position, null),
            new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.DueDate, null),
            new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.DueDate, "timeline"),
        ], _loads);
    }

    [Fact]
    public async Task Reset_loads_once_and_loads_nothing_when_the_page_holds_that_already()
    {
        Navigation.NavigateTo("?sort=DueDate");
        IRenderedComponent<NamedViewProbePage> page = Show();
        _loads.Clear();

        await page.InvokeAsync(() => page.Instance.ResetToAsync(new SavedViewSettings { Where = LATE }));
        await page.InvokeAsync(() => page.Instance.ResetToAsync(new SavedViewSettings { Where = LATE }));

        Assert.DoesNotContain("sort=", Navigation.Uri);
        Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.Position, null)], _loads);
    }

    [Fact]
    public async Task A_view_left_before_it_answers_loads_nothing_and_stays_off_the_page()
    {
        IRenderedComponent<NamedViewProbePage> page = Show();
        _loads.Clear();
        TaskCompletionSource<FoundView> left = Server.HoldNext<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default));
        Navigation.NavigateTo($"?named={LATE_VIEW}");
        Navigation.NavigateTo($"?named={DUE_VIEW}");

        await AnswerAsync(page, () => left.SetResult(new FoundView(LATE_SUMMARY)));

        Assert.Equal("Due", page.Instance.ViewName);
        Assert.Contains($"named={DUE_VIEW}", Navigation.Uri);
        Assert.Equal([new ProbeLoad(PROJECT, null, TaskSort.DueDate, null)], _loads);
    }

    [Fact]
    public async Task Other_parameters_that_come_while_the_view_is_read_wait_for_it_and_one_load_follows()
    {
        TaskCompletionSource<FoundView> held = Server.HoldNext<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default));
        Navigation.NavigateTo($"?named={LATE_VIEW}");
        IRenderedComponent<NamedViewProbePage> page = Show();
        page.Render(parameters => parameters.Add(probe => probe.Pane, "task 5"));
        Assert.Empty(_loads);

        await AnswerAsync(page, () => held.SetResult(new FoundView(LATE_SUMMARY)));

        page.WaitForAssertion(() => Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.Position, null)], _loads));
    }

    [Fact]
    public async Task Rows_of_a_page_left_before_they_answer_are_dropped_while_the_next_ones_default_is_read()
    {
        _heldLoads[PROJECT] = new TaskCompletionSource<string>();
        IRenderedComponent<NamedViewProbePage> page = Show();
        TaskCompletionSource<PageDefault> reading = Server.HoldNext<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        page.Render(parameters => parameters.Add(probe => probe.ProjectId, OTHER));

        await page.InvokeAsync(() => _heldLoads[PROJECT].SetResult("left"));
        await page.InvokeAsync(Task.Yield);
        Assert.Null(page.Instance.Shown);

        reading.SetResult(new PageDefault(null, true));
        page.WaitForAssertion(() => Assert.Equal($"rows of {OTHER}", page.Instance.Shown));
    }

    [Fact]
    public async Task An_address_picked_while_a_views_rows_load_is_kept()
    {
        IRenderedComponent<NamedViewProbePage> page = Show();
        TaskCompletionSource<FoundView> held = Server.HoldNext<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default));
        Navigation.NavigateTo($"?named={LATE_VIEW}");
        _heldLoads[PROJECT] = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        held.SetResult(new FoundView(LATE_SUMMARY));
        page.WaitForAssertion(() => Assert.Equal(LATE_TEXT, _loads[^1].Where));

        await page.InvokeAsync(() => Navigation.NavigateTo($"?named={DUE_VIEW}"));
        _heldLoads[PROJECT].SetResult("rows");

        page.WaitForAssertion(() => Assert.Contains("sort=DueDate", Navigation.Uri));
        Assert.Contains($"named={DUE_VIEW}", Navigation.Uri);
        Assert.Equal("Due", page.Instance.ViewName);
        Assert.Equal((null, TaskSort.DueDate), (_loads[^1].Where, _loads[^1].Sort));
    }

    [Fact]
    public void Returning_to_a_page_loads_it_again()
    {
        IRenderedComponent<NamedViewProbePage> page = Show();

        page.Render(parameters => parameters.Add(probe => probe.ProjectId, OTHER));
        page.Render(parameters => parameters.Add(probe => probe.ProjectId, PROJECT));

        Assert.Equal([PROJECT, OTHER, PROJECT], _loads.Select(load => load.ProjectId));
    }

    [Fact]
    public async Task A_load_that_failed_is_tried_again_by_the_next_parameters()
    {
        IRenderedComponent<NamedViewProbePage> page = Show();
        _loads.Clear();
        _heldLoads[PROJECT] = new TaskCompletionSource<string>();
        await page.InvokeAsync(() => Navigation.NavigateTo("?sort=DueDate"));
        Task<Exception> failing = Renderer.UnhandledException;
        _heldLoads[PROJECT].SetException(new HttpRequestException("offline"));
        Assert.IsType<HttpRequestException>(await failing);
        _heldLoads.Remove(PROJECT);

        await page.InvokeAsync(() => Navigation.NavigateTo("?sort=DueDate&task=5"));

        ProbeLoad byDueDate = new(PROJECT, null, TaskSort.DueDate, null);
        Assert.Equal([byDueDate, byDueDate], _loads);
    }

    [Fact]
    public async Task A_view_whose_read_failed_is_read_again_by_the_next_parameters()
    {
        IRenderedComponent<NamedViewProbePage> page = Show();
        _loads.Clear();
        TaskCompletionSource<FoundView> held = Server.HoldNext<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default));
        await page.InvokeAsync(() => Navigation.NavigateTo($"?named={LATE_VIEW}"));
        Task<Exception> failing = Renderer.UnhandledException;
        held.SetException(new HttpRequestException("offline"));
        Assert.IsType<HttpRequestException>(await failing);

        await page.InvokeAsync(() => Navigation.NavigateTo($"?named={LATE_VIEW}&task=5"));

        Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.Position, null)], _loads);
        Assert.Equal("Late", page.Instance.ViewName);
    }

    [Theory]
    [InlineData("sort=-DueDate", null, TaskSort.DueDate)]
    [InlineData("filter=", "", TaskSort.Position)]
    public async Task A_filter_or_sort_picked_while_the_defaults_rows_load_is_kept_and_loads_once(string picked, string? where, TaskSort sort)
    {
        string? whereText = where is null ? null : FilterAddress.Write(ReadyFilters.Of(ReadyFilter.WaitingOnMe));
        string address = picked + Uri.EscapeDataString(whereText ?? string.Empty);
        IRenderedComponent<NamedViewProbePage> page = await ShowDefaultWithRowsHeldAsync(new SavedViewSettings { Where = LATE, Sort = TaskSort.PushCount });

        await page.InvokeAsync(() => Navigation.NavigateTo($"?{address}"));
        _heldLoads[PROJECT].SetResult("rows");

        page.WaitForAssertion(() => Assert.Equal("rows", page.Instance.Shown));
        Assert.EndsWith($"?{address}", Navigation.Uri);
        Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.PushCount, null), new ProbeLoad(PROJECT, whereText, sort, null)], _loads);
    }

    [Fact]
    public async Task A_task_opened_while_the_defaults_rows_load_stays_open_beside_the_default_with_no_other_load()
    {
        IRenderedComponent<NamedViewProbePage> page = await ShowDefaultWithRowsHeldAsync(new SavedViewSettings { Where = LATE, Sort = TaskSort.DueDate });

        await page.InvokeAsync(() => Navigation.NavigateTo("?task=5"));
        _heldLoads[PROJECT].SetResult("rows");

        page.WaitForAssertion(() => Assert.Contains("filter=", Navigation.Uri));
        Assert.Contains("task=5", Navigation.Uri);
        Assert.Contains("sort=DueDate", Navigation.Uri);
        Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.DueDate, null)], _loads);
    }

    [Fact]
    public async Task A_task_closed_while_a_views_rows_load_stays_closed_and_the_view_shown()
    {
        IRenderedComponent<NamedViewProbePage> page = Show();
        _loads.Clear();
        TaskCompletionSource<FoundView> held = Server.HoldNext<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default));
        await page.InvokeAsync(() => Navigation.NavigateTo($"?named={LATE_VIEW}&task=5"));
        _heldLoads[PROJECT] = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        held.SetResult(new FoundView(LATE_SUMMARY));
        page.WaitForAssertion(() => Assert.Single(_loads));

        await page.InvokeAsync(() => Navigation.NavigateTo($"?named={LATE_VIEW}"));
        _heldLoads[PROJECT].SetResult("rows");

        page.WaitForAssertion(() => Assert.Contains("filter=", Navigation.Uri));
        Assert.DoesNotContain("task=", Navigation.Uri);
        Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.Position, null)], _loads);
    }

    [Fact]
    public async Task Settings_picked_without_an_address_of_their_own_while_the_defaults_rows_load_are_kept()
    {
        IRenderedComponent<NamedViewProbePage> page = await ShowDefaultWithRowsHeldAsync(new SavedViewSettings { Where = LATE });

        Task picking = page.InvokeAsync(() => page.Instance.ResetToAsync(new SavedViewSettings()));
        _heldLoads[PROJECT].SetResult("rows");
        await picking;
        await page.InvokeAsync(Task.Yield);

        Assert.DoesNotContain("filter=", Navigation.Uri);
        Assert.Equal([new ProbeLoad(PROJECT, LATE_TEXT, TaskSort.Position, null), new ProbeLoad(PROJECT, null, TaskSort.Position, null)], _loads);
    }

    [Theory]
    [InlineData(null, "", TaskSort.Position)]
    [InlineData(TaskSort.PushCount, "", TaskSort.PushCount)]
    [InlineData(TaskSort.PushCount, "?filter=", TaskSort.Position)]
    public void Leaving_a_view_for_an_address_without_a_sort_puts_the_pages_own_order_back_with_one_load(TaskSort? defaultSort, string query, TaskSort expected)
    {
        Serve(defaultSort is { } saved ? new SavedViewSettings { Sort = saved } : null);
        IRenderedComponent<NamedViewProbePage> page = Show();
        Navigation.NavigateTo($"?named={DUE_VIEW}");
        Assert.Equal(TaskSort.DueDate, _loads[^1].Sort);
        _loads.Clear();
        string? where = query.Length > 0 ? LATE_TEXT : null;

        Navigation.NavigateTo($"{new Uri(Navigation.Uri).AbsolutePath}{query}{Uri.EscapeDataString(where ?? string.Empty)}");

        Assert.Null(page.Instance.ViewName);
        Assert.Equal([new ProbeLoad(PROJECT, where, expected, null)], _loads);
    }

    /// <summary>Shows the page on the default <paramref name="settings" />, read but not yet answered with rows.</summary>
    private async Task<IRenderedComponent<NamedViewProbePage>> ShowDefaultWithRowsHeldAsync(SavedViewSettings settings)
    {
        TaskCompletionSource<PageDefault> reading = Server.HoldNext<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        _heldLoads[PROJECT] = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        IRenderedComponent<NamedViewProbePage> page = Show();
        reading.SetResult(new PageDefault(new SavedViewSummary(1, "Default", true, settings), true));
        page.WaitForAssertion(() => Assert.Single(_loads));
        await page.InvokeAsync(Task.Yield);
        return page;
    }

    /// <summary>Runs <paramref name="answer" /> and waits until <paramref name="page" /> has rendered after it.</summary>
    private static Task AnswerAsync(IRenderedComponent<NamedViewProbePage> page, Action answer)
    {
        int renders = page.RenderCount;
        answer();
        page.WaitForState(() => page.RenderCount > renders);
        return page.InvokeAsync(Task.Yield);
    }

    private void Serve(SavedViewSettings? settings) => Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
        new PageDefault(settings is null ? null : new SavedViewSummary(1, "Default", true, settings), true));

    private IRenderedComponent<NamedViewProbePage> Show() => Render<NamedViewProbePage>(parameters => parameters
        .Add(probe => probe.ProjectId, PROJECT)
        .Add(probe => probe.OnRead, ReadAsync));

    private Task<string> ReadAsync(ProbeLoad load)
    {
        _loads.Add(load);
        return _heldLoads.TryGetValue(load.ProjectId, out TaskCompletionSource<string>? held) ? held.Task : Task.FromResult($"rows of {load.ProjectId}");
    }
}
