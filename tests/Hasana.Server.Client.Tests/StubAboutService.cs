using Hasana.Application.About;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IAboutService" /> that answers every call with the same task.</summary>
internal sealed class StubAboutService(Task<AboutInfo> about) : IAboutService
{
    public Task<AboutInfo> GetAboutAsync(CancellationToken cancellationToken) => about;
}
