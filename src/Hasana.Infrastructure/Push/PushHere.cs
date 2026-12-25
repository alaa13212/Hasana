using Hasana.Application.Push;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

internal sealed class PushHere(HasanaDbContext db, ICurrentBrowser browser) : IPushHere
{
    private IQueryable<PushDevice> Here => db.PushDevices.Where(device => device.BrowserKey == browser.Key);

    public Task EndForOthersAsync(long personId, CancellationToken cancellationToken) => EndAsync(Here.Where(device => device.PersonId != personId), cancellationToken);

    public Task EndElsewhereAsync(long personId, CancellationToken cancellationToken) =>
        db.PushDevices.Where(device => device.PersonId == personId && device.BrowserKey != browser.Key).ExecuteDeleteAsync(cancellationToken);

    public Task EndAsync(CancellationToken cancellationToken) => EndAsync(Here, cancellationToken);

    public async Task SilenceAsync(CancellationToken cancellationToken)
    {
        if (browser.Key is not null)
            await Here.ExecuteUpdateAsync(set => set.SetProperty(device => device.Address, (string?)null), cancellationToken);
    }

    private async Task EndAsync(IQueryable<PushDevice> devices, CancellationToken cancellationToken)
    {
        if (browser.Key is not null)
            await devices.ExecuteDeleteAsync(cancellationToken);
    }
}
