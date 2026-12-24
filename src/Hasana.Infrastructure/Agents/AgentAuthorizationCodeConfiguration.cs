using Hasana.Domain.Agents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Agents;

/// <summary>Stores <see cref="AgentAuthorizationCode.Access" /> and <see cref="AgentAuthorizationCode.SignInMethod" /> as their names.</summary>
internal sealed class AgentAuthorizationCodeConfiguration : IEntityTypeConfiguration<AgentAuthorizationCode>
{
    private const int MAX_ACCESS_LENGTH = 20;
    private const int MAX_SIGN_IN_METHOD_LENGTH = 20;

    public void Configure(EntityTypeBuilder<AgentAuthorizationCode> builder)
    {
        builder.Property(code => code.Access).HasConversion<string>().HasMaxLength(MAX_ACCESS_LENGTH);
        builder.Property(code => code.SignInMethod).HasConversion<string>().HasMaxLength(MAX_SIGN_IN_METHOD_LENGTH);
    }
}
