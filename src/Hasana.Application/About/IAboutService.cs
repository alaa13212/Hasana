using Hasana.RemoteService;

namespace Hasana.Application.About;

[RemoteService]
public interface IAboutService
{
    /// <summary>The release serving the request and the schema its database is at.</summary>
    Task<AboutInfo> GetAboutAsync(CancellationToken cancellationToken);
}
