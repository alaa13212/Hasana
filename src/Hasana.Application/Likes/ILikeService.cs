using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Likes;

[RemoteService]
public interface ILikeService
{
    /// <summary>
    ///     Gives the caller's Like to a thing they may read, or takes it back; asking for what is so already changes nothing. Refuses with
    ///     <see cref="Refusal.UnknownTask" />, <see cref="Refusal.UnknownComment" />, for a deleted comment too,
    ///     <see cref="Refusal.UnknownStatusUpdate" />, or <see cref="Refusal.UnknownLikedKind" />.
    /// </summary>
    Task SetLikeAsync(LikeForm form, CancellationToken cancellationToken);
}
