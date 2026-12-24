using Hasana.Application.Reports;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Reports;

/// <summary>A screen that shows a <typeparamref name="TReport" /> over the period its address names.</summary>
public abstract class ReportScreenBase<TReport> : ActingComponentBase where TReport : class
{
    private (string? Period, string? From, string? To)? _loaded;

    /// <summary>The period the address names; null for the one a Report starts on.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ReportAddress.PERIOD_QUERY)]
    public string? Period { get; set; }

    /// <summary>The first day the address names, for the reader's own dates.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ReportAddress.FROM_QUERY)]
    public string? From { get; set; }

    /// <summary>The last day the address names, for the reader's own dates.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ReportAddress.TO_QUERY)]
    public string? To { get; set; }

    /// <summary>The Report shown; null while the first is read and after one was refused.</summary>
    protected TReport? Report { get; private set; }

    /// <summary>The period picked.</summary>
    protected ReportPeriodQuery Picked => new() { Period = ReportAddress.ReadPeriod(Period), From = ReportAddress.ReadDay(From), To = ReportAddress.ReadDay(To) };

    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();
        if (_loaded == (Period, From, To))
            return;

        _loaded = (Period, From, To);
        await LoadAsync();
        if (IsMissing)
            Report = null;
    }

    protected override async Task ReadAsync(CancellationToken cancellationToken) => Report = await ReadReportAsync(Picked, cancellationToken);

    /// <summary>Reads the Report over the period of <paramref name="query" />.</summary>
    protected abstract Task<TReport> ReadReportAsync(ReportPeriodQuery query, CancellationToken cancellationToken);
}
