using Hasana.Domain.Jobs;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Database;

internal sealed class HasanaDbContext(DbContextOptions<HasanaDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<Organisation> Organisations => Set<Organisation>();

    public DbSet<OrganisationSettingChange> OrganisationSettingChanges => Set<OrganisationSettingChange>();

    public DbSet<Person> People => Set<Person>();

    /// <summary>The keys that seal session cookies.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>Whether setup has run, recording the organisation.</summary>
    public Task<bool> IsSetUpAsync(CancellationToken cancellationToken) => Organisations.AnyAsync(cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AssemblyMarker).Assembly);
}
