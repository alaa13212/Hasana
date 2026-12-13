using Hasana.Domain.Agents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Agents;

/// <summary>Stores <see cref="AgentAuthorizationCode.Access" /> as its name.</summary>
internal sealed class AgentAuthorizationCodeConfiguration : IEntityTypeConfiguration<AgentAuthorizationCode>
{
    private const int MAX_ACCESS_LENGTH = 20;

    public void Configure(EntityTypeBuilder<AgentAuthorizationCode> builder) =>
        builder.Property(code => code.Access).HasConversion<string>().HasMaxLength(MAX_ACCESS_LENGTH);
}
