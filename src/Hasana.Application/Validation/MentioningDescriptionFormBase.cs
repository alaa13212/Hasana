namespace Hasana.Application.Validation;

/// <summary>What changing a description whose Mentions are told of asks: the new description, and whether its writer is done with it.</summary>
public abstract class MentioningDescriptionFormBase : DescriptionFormBase
{
    /// <summary>Whether the writer leaves the text with this save, which settles the Mentions they put into it.</summary>
    public bool IsLeaving { get; set; }
}
