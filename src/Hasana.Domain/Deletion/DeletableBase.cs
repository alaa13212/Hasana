using Hasana.Domain.People;

namespace Hasana.Domain.Deletion;

/// <summary>What a task, project, goal, Form, template, attachment or comment holds while it can be deleted and restored.</summary>
public abstract class DeletableBase
{
    /// <summary>When it was deleted; null while it stands.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>The id of the person who deleted it; null while it stands.</summary>
    public long? DeletedById { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Person? DeletedBy { get; set; }

    /// <summary>Whether it is deleted.</summary>
    public bool IsDeleted => DeletedAt is not null;

    /// <summary>Deletes it as the person with <paramref name="personId" /> at <paramref name="now" />.</summary>
    public void Delete(long personId, DateTimeOffset now)
    {
        DeletedAt = now;
        DeletedById = personId;
    }

    /// <summary>Brings it back.</summary>
    public virtual void Restore()
    {
        DeletedAt = null;
        DeletedById = null;
    }
}
