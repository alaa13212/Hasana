using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Pictures;

internal sealed class PersonPictureAddresses(IPersonPictureService pictures, ILogger<PersonPictureAddresses> logger) : IPersonPictureAddresses
{
    public event EventHandler? Changed;

    private Dictionary<long, long> _pictures = new();
    private long _lastRead;

    public string? Find(long personId, PersonPictureSize size) => _pictures.TryGetValue(personId, out long pictureId) ? PersonPictureRoutes.PathOf(pictureId, size) : null;

    public async Task ReloadAsync()
    {
        long read = ++_lastRead;
        try
        {
            IReadOnlyList<ShownPersonPicture> shown = await pictures.GetPicturesAsync(CancellationToken.None);
            if (read != _lastRead)
                return;

            _pictures = shown.ToDictionary(picture => picture.PersonId, picture => picture.PictureId);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception failure) when (failure is HttpRequestException or RemoteServiceException or RefusedException)
        {
            logger.LogWarning(failure, "Person pictures: reading who has one failed, so those known before stay.");
        }
    }
}
