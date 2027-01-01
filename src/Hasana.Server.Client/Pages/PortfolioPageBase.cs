using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page about one portfolio, which reads the portfolio afresh when the address names another and watches it while it shows.</summary>
public abstract class PortfolioPageBase : ActingComponentBase
{
    private long _shownPortfolioId;

    /// <summary>The id of the portfolio the page shows.</summary>
    [Parameter]
    public long PortfolioId { get; set; }

    [Inject]
    protected IPortfolioService PortfolioService { get; set; } = null!;

    /// <summary>The portfolio as the caller may read it; null until it is read or when it cannot be.</summary>
    protected PortfolioDetail? Detail => Changes.Shown;

    /// <summary>The portfolio as last read, with the person's changes made to it at once.</summary>
    protected ShownWithChanges<PortfolioDetail> Changes { get; }

    protected override IEnumerable<LiveItem> Watching =>
        IsMissing ? [LiveItem.PortfolioList]
        : Detail is { } detail ? WatchingOf(detail)
        : [];

    protected override ReadSource LoadsFor => new(this, PortfolioId);

    protected PortfolioPageBase() => Changes = new ShownWithChanges<PortfolioDetail>(StateHasChanged);

    protected override async Task OnParametersSetAsync()
    {
        if (_shownPortfolioId != PortfolioId)
        {
            _shownPortfolioId = PortfolioId;
            StopReading();
            Changes.Clear();
            Changes.Resume(Before, PortfolioId);
            OnPortfolioChanged();
        }

        await base.OnParametersSetAsync();
    }

    protected override Task ReadAsync(CancellationToken cancellationToken) => Changes.ReadAsync(() => PortfolioService.GetPortfolioAsync(PortfolioId, cancellationToken));

    /// <summary>What the page watches while it shows <paramref name="detail" />: the portfolio itself unless a page adds more.</summary>
    protected virtual IEnumerable<LiveItem> WatchingOf(PortfolioDetail detail) => [new(LiveItemKind.Portfolio, PortfolioId)];

    /// <summary>Forgets what the page kept of the portfolio it showed before the address named another.</summary>
    protected virtual void OnPortfolioChanged()
    {
    }
}
