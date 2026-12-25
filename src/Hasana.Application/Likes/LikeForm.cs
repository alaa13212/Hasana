using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Likes;

namespace Hasana.Application.Likes;

/// <summary>What giving a Like or taking it back asks: the thing liked, and whether the caller likes it from now on.</summary>
public sealed class LikeForm
{
    [DefinedValue(Refusal.UnknownLikedKind)]
    public LikedKind Kind { get; set; }

    /// <summary>The id of the task, comment, or Status update of a project or a goal.</summary>
    public long ItemId { get; set; }

    public bool IsLiked { get; set; }
}
