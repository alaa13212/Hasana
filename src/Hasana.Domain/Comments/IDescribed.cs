namespace Hasana.Domain.Comments;

/// <summary>An item with a description that people write in an editor that saves itself.</summary>
public interface IDescribed
{
    /// <summary>The description as stored.</summary>
    string Description { get; }

    /// <summary>The last save an editor numbered.</summary>
    SaveTurn DescriptionTurn { get; set; }

    /// <summary>Replaces the description.</summary>
    void Describe(StoredText description);
}
