using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Stores an Inbox item's queue, kind and goal result as names, and keeps the people it names.</summary>
internal sealed class InboxItemConfiguration : IEntityTypeConfiguration<InboxItem>
{
    private const int MAX_NAME_LENGTH = 30;
    private const int MAX_KIND_LENGTH = 40;

    public void Configure(EntityTypeBuilder<InboxItem> builder)
    {
        builder.Property(item => item.Queue).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.Property(item => item.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.Property(item => item.GoalResult).HasGoalStatus();
        builder.Property(item => item.MissingExpected).IsStoredAsJson();
        builder.ComplexProperty(item => item.DueDateMove);
        builder.HasOne(item => item.Actor).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.GivenTo).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.Rule).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(item => item.Task).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.Comment).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.Team).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.AsanaProject).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.AgentConnection).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}
