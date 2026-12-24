using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A group a person makes on their own My Tasks to sort their work; nobody else sees it.</summary>
[Index(nameof(PersonId), nameof(Position))]
public sealed class MyTaskSection : ISection
{
    /// <summary>How many sections a person may keep.</summary>
    public const int MAX_PER_PERSON = 50;

    /// <summary>How long a removed section can be put back.</summary>
    public static readonly TimeSpan UNDO_LIFETIME = TimeSpan.FromMinutes(5);

    public long Id { get; set; }

    public long PersonId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the section stands among the person's sections, counting from 1; a removed one keeps the number it had.</summary>
    public int Position { get; set; }

    /// <summary>When the person removed the section, whose tasks then show in Recently assigned; null while they keep it.</summary>
    public DateTimeOffset? RemovedAt { get; set; }

    public Person Person { get; set; } = null!;

    /// <summary>Whether the section was removed and can still be put back at <paramref name="now" />.</summary>
    public bool CanRestore(DateTimeOffset now) => now < RemovedAt + UNDO_LIFETIME;
}
