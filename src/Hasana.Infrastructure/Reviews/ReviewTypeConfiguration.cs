using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Leaves a Review type without a preselected kind when the kind goes.</summary>
internal sealed class ReviewTypeConfiguration : IEntityTypeConfiguration<ReviewType>
{
    public void Configure(EntityTypeBuilder<ReviewType> builder) =>
        builder.HasOne(type => type.DeliverableKind).WithMany().OnDelete(DeleteBehavior.SetNull);
}
