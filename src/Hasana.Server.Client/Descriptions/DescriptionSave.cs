using Hasana.Domain.Comments;

namespace Hasana.Server.Client.Descriptions;

/// <summary>One save of a text that saves itself: what it says, whether its writer leaves the text with it, and which of its editor's saves it is.</summary>
public sealed record DescriptionSave(string Text, bool IsLeaving, SaveTurn Turn)
{
    /// <summary>What the text was written over, for one that waited for a connection; null for one that replaces whatever stands.</summary>
    public WrittenOver? Over { get; init; }

    /// <summary>Which writing of the text its writer started from.</summary>
    public required int StartedFrom { get; init; }
}
