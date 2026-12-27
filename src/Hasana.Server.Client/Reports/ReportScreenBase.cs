using Hasana.Application.Reports;
using Hasana.Domain.Reports;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Reports;

/// <summary>A screen that shows a Report over the period and by the grouping its address names, as it was when opened.</summary>
public abstract class ReportScreenBase : ActingComponentBase
{
    private (ReportSubject? Subject, string? Period, string? From, string? To, string? Group)? _loaded;

    /// <summary>The period the address names; null for the one a Report starts on.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ReportAddress.PERIOD_QUERY)]
    public string? Period { get; set; }

    /// <summary>The first day the address names, for the reader's own dates.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ReportAddress.FROM_QUERY)]
    public string? From { get; set; }

    /// <summary>The last day the address names, for the reader's own dates.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ReportAddress.TO_QUERY)]
    public string? To { get; set; }

    /// <summary>How the address groups the table; null for the way it starts.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ReportAddress.GROUP_QUERY)]
    public string? Group { get; set; }

    /// <summary>The Report shown; null while the first is read and after one was refused.</summary>
    protected WorkReport? Report { get; private set; }

    /// <summary>Whether a Report is being read, while the one before it still shows.</summary>
    protected bool IsReading { get; private set; }

    /// <summary>What the Report is on; null for the reader's own.</summary>
    protected virtual ReportSubject? Subject => null;

    /// <summary>What every number of the Report shown shares: whose it is, its days and its grouping.</summary>
    protected ReportCondition Counted => new() { Subject = Subject, PersonId = Subject is null ? Me?.Id : null, Dates = Report?.Dates, By = Report?.Breakdown?.By };

    /// <summary>Whether the reader may not open the Report, whatever its period.</summary>
    protected bool IsUnreadable => IsMissing && Refusal != Application.Refusals.Refusal.InvalidReportPeriod;

    /// <summary>The period and the grouping picked.</summary>
    protected ReportQuery Picked => new() { Period = ReportAddress.ReadPeriod(Period), From = ReportAddress.ReadDay(From), To = ReportAddress.ReadDay(To), By = ReportAddress.ReadGrouping(Group) };

    [CascadingParameter]
    private SignedInPerson? Me { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();
        if (_loaded == (Subject, Period, From, To, Group))
            return;

        if (_loaded?.Subject != Subject)
            Report = null;

        _loaded = (Subject, Period, From, To, Group);
        IsReading = true;
        try
        {
            await LoadAsync();
        }
        finally
        {
            IsReading = _loaded != (Subject, Period, From, To, Group);
        }

        if (IsMissing)
            Report = null;
    }

    protected override async Task ReadAsync(CancellationToken cancellationToken) => Report = await ReadReportAsync(Picked, cancellationToken);

    /// <summary>Reads the Report over the period of <paramref name="query" />.</summary>
    protected abstract Task<WorkReport> ReadReportAsync(ReportQuery query, CancellationToken cancellationToken);
}
