using System.Reflection;
using Hasana.Application.About;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.About;

internal sealed class AboutService(HasanaDbContext db) : IAboutService
{
    private static readonly string VERSION = typeof(AboutService).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public async Task<AboutInfo> GetAboutAsync(CancellationToken cancellationToken) =>
        new(VERSION, (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Last());
}
