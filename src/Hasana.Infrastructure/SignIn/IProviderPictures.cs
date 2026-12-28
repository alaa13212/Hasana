namespace Hasana.Infrastructure.SignIn;

/// <summary>Follows the pictures people have at the sign-in provider.</summary>
internal interface IProviderPictures
{
    /// <summary>Has the picture <paramref name="signedIn" /> leads to fetched in the background; one that cannot be asked for is logged and left out.</summary>
    Task FollowAsync(ProviderSignedIn signedIn);
}
