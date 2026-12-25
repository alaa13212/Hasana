using Hasana.Domain.Slack;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Slack;

/// <summary>Stores the problem of the connection to Slack as its name.</summary>
internal sealed class SlackConnectionConfiguration : IEntityTypeConfiguration<SlackConnection>
{
    private const int MAX_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<SlackConnection> builder) => builder.Property(connection => connection.Problem).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
}
