using Hasana.Domain.Drafts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Drafts;

/// <summary>Stores a draft's links as JSON, keeps the files uploaded for it, ties it to the one item it belongs to, and hides the drafts of deleted items.</summary>
internal sealed class DraftConfiguration : IEntityTypeConfiguration<Draft>
{
    private const string ONE_PLACE_CONSTRAINT = "ck_drafts_one_place";

    public void Configure(EntityTypeBuilder<Draft> builder)
    {
        builder.OwnsMany(draft => draft.Links, links => links.ToJson());
        builder.HasOne(draft => draft.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(draft => draft.Task).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(draft => draft.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(draft => draft.Goal).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(draft => draft.StatusUpdate).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(draft => draft.Deliverable).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(draft => draft.Attachments).WithOne(attachment => attachment.Draft).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(draft => draft.Form).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(draft => new { draft.AuthorId, draft.TaskId, draft.ProjectId, draft.GoalId, draft.StatusUpdateId, draft.DeliverableId, draft.FormId }).IsUnique().AreNullsDistinct(false);
        builder.ToTable(table => table.HasCheckConstraint(ONE_PLACE_CONSTRAINT, "num_nonnulls(task_id, project_id, goal_id, status_update_id, deliverable_id, form_id) = 1"));
        builder.HasQueryFilter(draft => (draft.TaskId == null || draft.Task != null) && (draft.ProjectId == null || draft.Project != null) && (draft.GoalId == null || draft.Goal != null) && (draft.FormId == null || draft.Form != null));
    }
}
