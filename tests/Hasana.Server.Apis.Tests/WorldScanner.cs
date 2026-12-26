using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Attachments;
using Microsoft.Extensions.Configuration;

namespace Hasana.Server.Apis.Tests;

/// <summary>Has each file scanned by the daemon that <paramref name="scanner" /> finds for the calling test.</summary>
internal sealed class WorldScanner(Func<FakeClamAv> scanner) : IMalwareScanner
{
    public Task<ScanState> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        IConfiguration address = new ConfigurationBuilder().AddInMemoryCollection([new KeyValuePair<string, string?>(FakeClamAv.SETTING, scanner().Address)]).Build();
        return new ClamAvScanner(MalwareScanSettings.Read(address)).ScanAsync(content, cancellationToken);
    }
}
