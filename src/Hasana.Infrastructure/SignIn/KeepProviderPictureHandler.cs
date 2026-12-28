using System.Net.Sockets;
using System.Text.Json;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Network;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Fetches the picture a person has at the sign-in provider and keeps it when it is another than before; one that cannot be had leaves what was kept until the next sign-in.</summary>
internal sealed class KeepProviderPictureHandler(
    HasanaDbContext db,
    IProviderClient provider,
    IHttpClientFactory httpClients,
    IHostResolver resolver,
    IOrganisationSecrets secrets,
    IPersonPictures pictures,
    TimeProvider clock,
    ILogger<KeepProviderPictureHandler> logger) : IJobHandler<KeepProviderPicture>
{
    /// <summary>The name of the <see cref="HttpClient" /> that downloads pictures.</summary>
    public const string HTTP_CLIENT_NAME = "ProviderPictures";

    /// <summary>How long finding and downloading one picture may take.</summary>
    public static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(20);

    public async Task HandleAsync(KeepProviderPicture job, CancellationToken cancellationToken)
    {
        try
        {
            await FetchAsync(job, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Provider pictures: a picture could not be kept. PersonId={PersonId}", job.PersonId);
        }
    }

    private async Task FetchAsync(KeepProviderPicture job, CancellationToken cancellationToken)
    {
        if (await TryFetchAsync(job, cancellationToken) is not { } content)
            return;

        NewPersonPicture picture = new(job.PersonId, PersonPictureSource.Provider, content);
        if (await db.PersonPictures.AnyAsync(kept => kept.PersonId == picture.PersonId && kept.Source == picture.Source && kept.FileHash == picture.FileHash, cancellationToken))
            return;

        try
        {
            await pictures.KeepAsync(picture, cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogInformation("Provider pictures: a picture was refused. PersonId={PersonId} Reason={Reason}", job.PersonId, refused.Reason);
        }
    }

    /// <summary>The file of the picture; null when the provider names none or it cannot be had within <see cref="TIMEOUT" />.</summary>
    private async Task<byte[]?> TryFetchAsync(KeepProviderPicture job, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(TIMEOUT, clock);
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        Uri? address = null;
        try
        {
            address = (job.Address ?? await ReadAddressAsync(job.UserInfo, time.Token)).AsHttpsAddress();
            return address is null ? null : await DownloadAsync(address, time.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or SocketException or JsonException
                                          || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogInformation("Provider pictures: a picture could not be fetched. PersonId={PersonId} Host={Host} Reason={Reason}", job.PersonId, address?.Host, exception.Message);
            return null;
        }
    }

    private async Task<string?> ReadAddressAsync(ProviderUserInfo? userInfo, CancellationToken cancellationToken) => userInfo is null
        ? null
        : await provider.ReadPictureAddressAsync(userInfo with { AccessToken = secrets.Decrypt(userInfo.AccessToken, SecretPlace.ProviderAccessTokenOf(userInfo.Subject)) }, cancellationToken);

    private async Task<byte[]> DownloadAsync(Uri address, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await resolver.GetPublicAsync(httpClients.CreateClient(HTTP_CLIENT_NAME), address, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using Stream content = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await content.ReadWithinAsync(PersonPictureForm.SIZE_LIMIT, cancellationToken)
               ?? throw new HttpRequestException($"The picture is larger than {PersonPictureForm.SIZE_LIMIT} bytes.");
    }
}
