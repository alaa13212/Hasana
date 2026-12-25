using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Keeps the link of a Request chain when its team is deleted.</summary>
internal sealed class HandOffConfiguration : IEntityTypeConfiguration<HandOff>
{
    public void Configure(EntityTypeBuilder<HandOff> builder) => builder.HasOne(handOff => handOff.Team).WithMany().OnDelete(DeleteBehavior.SetNull);
}
