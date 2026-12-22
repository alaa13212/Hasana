using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Stores the places a status change moved as JSON.</summary>
internal sealed class StatusChangeConfiguration : IEntityTypeConfiguration<StatusChange>
{
    public void Configure(EntityTypeBuilder<StatusChange> builder) => builder.OwnsMany(change => change.MovedPlaces, places => places.ToJson());
}
