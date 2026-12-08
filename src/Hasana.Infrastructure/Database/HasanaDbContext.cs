using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Database;

internal sealed class HasanaDbContext(DbContextOptions<HasanaDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AssemblyMarker).Assembly);
}
