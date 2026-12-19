using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A section a person adds to Your move on their own My Tasks to sort their work; nobody else sees it.</summary>
[Index(nameof(PersonId), nameof(Position))]
public sealed class MyTaskSection : IPositioned
{
    public long Id { get; set; }

    public long PersonId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the section stands among the person's sections, counting from 1.</summary>
    public int Position { get; set; }

    public Person Person { get; set; } = null!;
}
