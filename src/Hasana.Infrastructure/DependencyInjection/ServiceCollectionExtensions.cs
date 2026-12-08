using Hasana.Application.About;
using Hasana.Application.Database;
using Hasana.Infrastructure.About;
using Hasana.Infrastructure.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    private const string CONNECTION_STRING_NAME = "Hasana";

    /// <summary>Registers the database and every Application interface Infrastructure implements.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<HasanaDbContext>(options => HasanaDatabase.Configure(options,
            configuration.GetConnectionString(CONNECTION_STRING_NAME)
            ?? throw new InvalidOperationException($"Set the database connection string in ConnectionStrings__{CONNECTION_STRING_NAME}.")));
        services.AddScoped<IDatabaseMigrator, DatabaseMigrator>();
        services.AddScoped<IAboutService, AboutService>();
        return services;
    }
}
