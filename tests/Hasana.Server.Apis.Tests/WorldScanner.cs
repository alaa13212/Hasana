using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Attachments;
using Microsoft.Extensions.Configuration;

namespace Hasana.Server.Apis.Tests;

/// <summary>Has each file scanned by the daemon that <paramref name="scanner" /> finds for the calling test, with its time limits on <paramref name="clock" />.</summary>
internal sealed class WorldScanner(Func<FakeClamAv> scanner, TimeProvider clock) : IMalwareScanner
{
    public Task<ScanState> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        IConfiguration address = new ConfigurationBuilder().AddInMemoryCollection([new KeyValuePair<string, string?>(FakeClamAv.SETTING, scanner().Address)]).Build();
        return new ClamAvScanner(MalwareScanSettings.Read(address), clock).ScanAsync(content, cancellationToken);
    }
}
