using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Hasana.Infrastructure.Database;

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the server.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<HasanaDbContext>
{
    private const string DESIGN_TIME_CONNECTION = "Host=localhost";

    public HasanaDbContext CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<HasanaDbContext> options = new();
        HasanaDatabase.Configure(options, DESIGN_TIME_CONNECTION);
        return new HasanaDbContext(options.Options);
    }
}
