using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Stores <see cref="ReviewVerdict.Kind" /> as its name, and keeps the reviewer who gave it.</summary>
internal sealed class ReviewVerdictConfiguration : IEntityTypeConfiguration<ReviewVerdict>
{
    private const int MAX_NAME_LENGTH = 30;

    public void Configure(EntityTypeBuilder<ReviewVerdict> builder)
    {
        builder.Property(verdict => verdict.Kind).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(verdict => verdict.Reviewer).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
