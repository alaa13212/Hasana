using System.ComponentModel.DataAnnotations.Schema;

namespace Hasana.Domain.Comments;

/// <summary>Which of the saves of one open editor a save is.</summary>
[ComplexType]
public sealed class SaveTurn
{
    /// <summary>The id the editor gave itself; empty for a save no editor numbers.</summary>
    public Guid EditorId { get; init; }

    /// <summary>How many saves the editor had sent, this one included.</summary>
    public int Number { get; init; }

    /// <summary>Whether an editor numbered the save.</summary>
    [NotMapped]
    public bool IsNumbered => EditorId != Guid.Empty;

    /// <summary>Whether the same editor sent this save before <paramref name="other" />.</summary>
    public bool IsBefore(SaveTurn other) => IsNumbered && EditorId == other.EditorId && Number < other.Number;
}
