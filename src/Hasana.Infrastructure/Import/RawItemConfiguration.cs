using Hasana.Domain.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Import;

/// <summary>Keeps one item per path of a project.</summary>
internal sealed class RawItemConfiguration : IEntityTypeConfiguration<RawItem>
{
    public void Configure(EntityTypeBuilder<RawItem> builder) =>
        builder.HasIndex(item => new { item.ProjectId, item.Path }).IsUnique().AreNullsDistinct(false);
}
