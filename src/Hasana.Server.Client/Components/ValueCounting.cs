using Hasana.Application.Filtering;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>Counts the tasks of the values that one list of the Filter menu offers, a moment after they show and again once the page shows another filter.</summary>
/// <param name="onCounted">Runs when the counts have come.</param>
internal sealed class ValueCounting(ITaskFilterService filters, TimeProvider clock, Func<Task> onCounted) : IDisposable
{
    /// <summary>How long the values stand before they are counted.</summary>
    private static readonly TimeSpan PAUSE = TimeSpan.FromMilliseconds(200);

    private CancellationTokenSource? _asking;

    /// <summary>What was asked last, or is to be asked once the page is read.</summary>
    private string? _asked;

    private bool _isDue;

    /// <summary>The counts of the filter the page shows; null while there are none.</summary>
    public FilterValueCounts? Counts { get; private set; }

    /// <summary>Counts what <paramref name="ask" /> says once its page is read, unless that was asked already; null counts nothing.</summary>
    public void Ask(ValueAsk? ask)
    {
        string? asked = ask is null ? null : $"{ask.Page.Filter} {string.Join(',', ask.Dates.Select(date => (date.Kind, date.Count, date.On)))}";
        if (asked != _asked)
        {
            Stop();
            (_asked, _isDue, Counts) = (asked, asked is not null, null);
        }

        if (!_isDue || ask is not { Page: { IsRead: true } page, Condition: { } condition })
            return;

        _isDue = false;
        _asking = new CancellationTokenSource();
        FilterCondition field = new() { Field = condition.Field, CustomName = condition.CustomName, CustomKind = condition.CustomKind, Operator = FilterOperator.Is };
        _ = CountAsync(new ValueCountForm { Page = page.Query, Field = field, Dates = [.. ask.Dates] }, _asking.Token);
    }

    public void Dispose() => Stop();

    private void Stop()
    {
        _asking?.Cancel();
        _asking?.Dispose();
        _asking = null;
    }

    private async Task CountAsync(ValueCountForm form, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(PAUSE, clock, cancellationToken);
            FilterValueCounts counts = await filters.CountValuesAsync(form, cancellationToken);
            if (counts.IsUnknown || cancellationToken.IsCancellationRequested)
                return;

            Counts = counts;
            await onCounted();
        }
        catch (Exception exception) when (exception is OperationCanceledException || exception.IsUnansweredCall())
        {
        }
    }
}
