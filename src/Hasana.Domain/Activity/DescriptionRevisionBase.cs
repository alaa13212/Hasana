using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Activity;

/// <summary>The description an item had before a description-changed entry of type <typeparamref name="TActivity" /> and the one it had after, as stored.</summary>
public abstract class DescriptionRevisionBase<TActivity> : IDescriptionRevision
    where TActivity : class
{
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long Id { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long ActivityId { get; set; }

    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Before { get; set; } = string.Empty;

    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string After { get; set; } = string.Empty;

    public int Version { get; set; }

    public TActivity Activity { get; set; } = null!;
}
