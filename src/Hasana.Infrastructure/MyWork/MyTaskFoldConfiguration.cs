using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyTaskFoldConfiguration : IEntityTypeConfiguration<MyTaskFold>
{
    public void Configure(EntityTypeBuilder<MyTaskFold> builder)
    {
        builder.HasOne(fold => fold.Section).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(fold => new { fold.PersonId, fold.SectionId, fold.Kind }).IsUnique().AreNullsDistinct(false);
    }
}
