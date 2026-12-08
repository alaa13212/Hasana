using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Hasana.Infrastructure.Database;

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the server.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<HasanaDbContext>
{
    public HasanaDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<HasanaDbContext>().UseNpgsql("Host=localhost").Options);
}
