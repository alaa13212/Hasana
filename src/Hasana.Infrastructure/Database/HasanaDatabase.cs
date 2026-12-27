using Hasana.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Hasana.Infrastructure.Database;

/// <summary>The one place the context's provider, conventions and the interceptor that folds search text are set, for the server and for design-time tools.</summary>
internal static class HasanaDatabase
{
    private static readonly Lazy<IModel> MODEL = new(BuildModel);

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        ConfigureCore(options, connectionString).UseModel(MODEL.Value);

    private static DbContextOptionsBuilder ConfigureCore(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention().AddInterceptors(new SearchTextInterceptor())
            .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));

    private static IModel BuildModel()
    {
        DbContextOptionsBuilder<HasanaDbContext> builder = new();
        ConfigureCore(builder, "Host=localhost");
        using HasanaDbContext db = new(builder.Options);
        return db.Model;
    }
}
