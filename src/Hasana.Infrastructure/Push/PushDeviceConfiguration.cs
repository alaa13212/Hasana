using Hasana.Domain.Push;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Push;

/// <summary>Stores a Push device's browser and system as names, and takes it with its person.</summary>
internal sealed class PushDeviceConfiguration : IEntityTypeConfiguration<PushDevice>
{
    private const int MAX_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<PushDevice> builder)
    {
        builder.Property(device => device.Browser).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.Property(device => device.System).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(device => device.Person).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}
