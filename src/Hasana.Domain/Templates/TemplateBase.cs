using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Deletion;
using Hasana.Domain.Names;
using Hasana.Domain.People;

namespace Hasana.Domain.Templates;

/// <summary>What every template has: a name, who made it and when, and who changed it last and when.</summary>
public abstract class TemplateBase : DeletableBase, INamed
{
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long CreatedById { get; set; }

    /// <summary>When the template was last changed; null for one never changed.</summary>
    public DateTimeOffset? ChangedAt { get; private set; }

    /// <summary>The id of the person who changed the template last; null for one never changed.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long? ChangedById { get; private set; }

    /// <summary>How many times the template was changed, a change of a description alone left out.</summary>
    public int Version { get; private set; }

    public Person CreatedBy { get; set; } = null!;

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Person? ChangedBy { get; set; }

    /// <summary>Records that the person with <paramref name="personId" /> changed the template at <paramref name="at" />.</summary>
    public void MarkChanged(long personId, DateTimeOffset at)
    {
        MarkDescribed(personId, at);
        Version++;
    }

    /// <summary>As <see cref="MarkChanged" />, for a change of a description alone, which leaves the version.</summary>
    public void MarkDescribed(long personId, DateTimeOffset at)
    {
        ChangedById = personId;
        ChangedAt = at;
    }
}
