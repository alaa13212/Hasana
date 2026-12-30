using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Projects;

/// <summary>A <see cref="Section" /> that was removed from its project, with what it held, while it can still be put back.</summary>
public sealed class RemovedSection : IWorkRecord
{
    /// <summary>How long a removed section can be put back.</summary>
    public static readonly TimeSpan UNDO_LIFETIME = MyTaskSection.UNDO_LIFETIME;

    /// <summary>The id the section had, and has again once it is put back.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public long Id { get; set; }

    public long ProjectId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The ids of the sections that stood before it in its project, in order, with those removed earlier that could still be put back.</summary>
    public long[] EarlierIds { get; set; } = [];

    public DateTimeOffset RemovedAt { get; set; }

    /// <summary>The ids of the tasks it held, in order.</summary>
    public long[] TaskIds { get; set; } = [];

    /// <summary>The ids of the people who kept it folded.</summary>
    public long[] FoldedByIds { get; set; } = [];

    /// <summary>The ids of the Forms that put their tasks in it.</summary>
    public long[] FormIds { get; set; } = [];

    /// <summary>The ids of the options of Forms that put a task in it when picked.</summary>
    public long[] FormOptionIds { get; set; } = [];

    public Project Project { get; set; } = null!;

    /// <summary>Whether the section can still be put back at <paramref name="now" />.</summary>
    public bool CanRestore(DateTimeOffset now) => now < RemovedAt + UNDO_LIFETIME;

    /// <summary>The index of the section's place among those with <paramref name="sectionIds" />, in order: right after the last of them that stood before it.</summary>
    public int PlaceAmong(List<long> sectionIds) => sectionIds.FindLastIndex(EarlierIds.Contains) + 1;
}
