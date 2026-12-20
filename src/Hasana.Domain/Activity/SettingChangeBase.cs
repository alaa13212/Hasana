using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;

namespace Hasana.Domain.Activity;

/// <summary>One entry in a change list of settings: from what, to what, who made the change and when.</summary>
public abstract class SettingChangeBase
{
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long Id { get; set; }

    /// <summary>The value before, one string per part.</summary>
    public string[] From { get; set; } = [];

    /// <summary>The value after, one string per part.</summary>
    public string[] To { get; set; } = [];

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long ChangedById { get; private set; }

    /// <summary>The person's name when the change was made.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string ChangedByName { get; private set; } = string.Empty;

    public DateTimeOffset ChangedAt { get; private set; }

    /// <summary>The person who made the change.</summary>
    public Person ChangedBy { get; set; } = null!;

    /// <summary>Records that <paramref name="person" /> made the change at <paramref name="at" />.</summary>
    public void RecordAuthor(Person person, DateTimeOffset at)
    {
        ChangedById = person.Id;
        ChangedByName = person.Name;
        ChangedAt = at;
    }
}
