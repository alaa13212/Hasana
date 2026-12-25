using System.Text.Json.Serialization;

namespace Hasana.Domain.Comments;

/// <summary>Which of the saves of one open editor a save is.</summary>
public sealed class SaveTurn
{
    /// <summary>The id the editor gave itself; empty for a save no editor numbers.</summary>
    public Guid EditorId { get; init; }

    /// <summary>How many saves the editor had sent, this one included; the same when it sends one again.</summary>
    public int Number { get; init; }

    /// <summary>Whether an editor numbered the save.</summary>
    [JsonIgnore]
    public bool IsNumbered => EditorId != Guid.Empty;
}
