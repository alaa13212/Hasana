using Hasana.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Database;

/// <summary>The one place the context's provider, conventions and the interceptor that folds search text are set, for the server and for design-time tools.</summary>
internal static class HasanaDatabase
{
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention().AddInterceptors(new SearchTextInterceptor())
            .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));
}
