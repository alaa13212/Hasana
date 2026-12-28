using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.People;

/// <summary>The pictures of the workspace's people, of which each person chooses their own.</summary>
[RemoteService]
public interface IPersonPictureService
{
    /// <summary>The picture of everyone in the workspace who has one, deactivated people included.</summary>
    [Authorize]
    Task<IReadOnlyList<ShownPersonPicture>> GetPicturesAsync(CancellationToken cancellationToken);

    /// <summary>The pictures kept of the caller that are not the one shown, in the order of their sources.</summary>
    [Authorize]
    Task<IReadOnlyList<PickablePersonPicture>> GetPickableAsync(CancellationToken cancellationToken);

    /// <summary>Shows the caller's picture from <paramref name="source" />, also after a removal. Refuses with <see cref="Refusal.UnknownPersonPicture" /> when there is none.</summary>
    [Authorize]
    Task PickAsync(PersonPictureSource source, CancellationToken cancellationToken);

    /// <summary>
    ///     Gives the caller a picture in place of the one they uploaded before. Refuses with <see cref="Refusal.InvalidPersonPicture" />,
    ///     <see cref="Refusal.SvgPersonPicture" /> and <see cref="Refusal.PersonPictureTooLarge" />.
    /// </summary>
    [Authorize]
    Task UploadAsync(PersonPictureForm form, CancellationToken cancellationToken);

    /// <summary>Removes the caller's own picture.</summary>
    [Authorize]
    Task RemoveOwnAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Removes the picture of a person, deactivated or not, for a workspace admin. Refuses with <see cref="Refusal.NotWorkspaceAdmin" /> and
    ///     <see cref="Refusal.UnknownPerson" />.
    /// </summary>
    [Authorize]
    Task RemoveAsync(long personId, CancellationToken cancellationToken);
}
