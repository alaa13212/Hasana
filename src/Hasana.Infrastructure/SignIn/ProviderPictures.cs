using Hasana.Application.Jobs;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Secrets;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

internal sealed class ProviderPictures(IJobQueue jobs, IOrganisationSecrets secrets, ILogger<ProviderPictures> logger) : IProviderPictures
{
    public async Task FollowAsync(ProviderSignedIn signedIn)
    {
        try
        {
            if (JobFor(signedIn) is { } job)
                await jobs.EnqueueAsync(job, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Provider pictures: the fetch of a picture could not be queued. PersonId={PersonId}", signedIn.PersonId);
        }
    }

    /// <summary>The job that fetches the picture the ID token names or else the user info may name; null when neither leads to one.</summary>
    private KeepProviderPicture? JobFor(ProviderSignedIn signedIn)
    {
        ProviderIdentity identity = signedIn.Identity;
        if (!string.IsNullOrWhiteSpace(identity.Picture))
            return identity.Picture.AsHttpsAddress() is { } address ? new KeepProviderPicture(signedIn.PersonId, address.AbsoluteUri, null) : null;

        if (identity.AccessToken is not { } token || signedIn.Provider.Configuration.UserInfoEndpoint.AsHttpsAddress() is not { } endpoint)
            return null;

        string held = secrets.Encrypt(token, SecretPlace.ProviderAccessTokenOf(identity.Subject));
        return new KeepProviderPicture(signedIn.PersonId, null, new ProviderUserInfo(endpoint.AbsoluteUri, identity.Subject, held));
    }
}
