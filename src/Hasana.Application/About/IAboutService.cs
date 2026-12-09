using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.About;

[RemoteService]
public interface IAboutService
{
    /// <summary>The release serving the request and the schema its database is at.</summary>
    [AllowAnonymous]
    Task<AboutInfo> GetAboutAsync(CancellationToken cancellationToken);
}
