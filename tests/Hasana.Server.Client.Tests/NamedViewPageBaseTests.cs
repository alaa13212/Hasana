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
