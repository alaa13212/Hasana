using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.PasswordResets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Jobs;

/// <summary>Finds the requests for a password reset link by what their payload holds.</summary>
internal sealed class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public void Configure(EntityTypeBuilder<Job> builder) =>
        builder.HasIndex(job => job.Payload).HasMethod("gin").HasOperators("jsonb_path_ops").HasFilter($"type = '{JobRunner<SendPasswordReset>.Type}'");
}
