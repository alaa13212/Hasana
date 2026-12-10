using Hasana.Domain.Invites;
using Hasana.Domain.Jobs;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Database;

internal sealed class HasanaDbContext(DbContextOptions<HasanaDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<Organisation> Organisations => Set<Organisation>();

    public DbSet<OrganisationSettingChange> OrganisationSettingChanges => Set<OrganisationSettingChange>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<Invite> Invites => Set<Invite>();

    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();

    public DbSet<SignInProvider> SignInProviders => Set<SignInProvider>();

    public DbSet<AdminSignInLink> AdminSignInLinks => Set<AdminSignInLink>();

    /// <summary>The keys that seal session cookies.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>Whether setup has run, recording the organisation.</summary>
    public Task<bool> IsSetUpAsync(CancellationToken cancellationToken) => Organisations.AnyAsync(cancellationToken);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<Language>().HaveConversion<LanguageConverter>().HaveMaxLength(LanguageConverter.MAX_LENGTH);

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AssemblyMarker).Assembly);
}
