using Hasana.Domain.Agents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Agents;

/// <summary>Stores <see cref="AgentConnection.Access" /> as its name, and keeps the person and client of a connection.</summary>
internal sealed class AgentConnectionConfiguration : IEntityTypeConfiguration<AgentConnection>
{
    private const int MAX_ACCESS_LENGTH = 20;

    public void Configure(EntityTypeBuilder<AgentConnection> builder)
    {
        builder.Property(connection => connection.Access).HasConversion<string>().HasMaxLength(MAX_ACCESS_LENGTH);
        builder.HasOne(connection => connection.Person).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(connection => connection.AgentClient).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
