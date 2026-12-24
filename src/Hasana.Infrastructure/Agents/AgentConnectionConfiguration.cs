using Hasana.Domain.Agents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Agents;

/// <summary>Stores <see cref="AgentConnection.Access" /> and <see cref="AgentConnection.SignInMethod" /> as their names, and keeps the person and client of a connection.</summary>
internal sealed class AgentConnectionConfiguration : IEntityTypeConfiguration<AgentConnection>
{
    private const int MAX_ACCESS_LENGTH = 20;
    private const int MAX_SIGN_IN_METHOD_LENGTH = 20;

    public void Configure(EntityTypeBuilder<AgentConnection> builder)
    {
        builder.Property(connection => connection.Access).HasConversion<string>().HasMaxLength(MAX_ACCESS_LENGTH);
        builder.Property(connection => connection.SignInMethod).HasConversion<string>().HasMaxLength(MAX_SIGN_IN_METHOD_LENGTH);
        builder.HasOne(connection => connection.Person).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(connection => connection.AgentClient).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
