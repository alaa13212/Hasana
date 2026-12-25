namespace Hasana.Application.Drafts;

/// <summary>A draft as the screen that restores it follows it.</summary>
public interface IKeptDraft
{
    /// <summary>How many times it was saved.</summary>
    long Version { get; }
}
